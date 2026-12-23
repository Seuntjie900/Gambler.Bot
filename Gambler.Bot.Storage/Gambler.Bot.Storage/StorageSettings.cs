using Gambler.Bot.Core.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Gambler.Bot.Storage
{
    public enum StorageProvider
    {
        None,
        Sqlite,
        SqlServer,
        /// <summary>MariaDB and MySQL. The name is stored in settings, so it stays as it was.</summary>
        MySql,
        PostgreSql,
    }

    /// <summary>Which database the bot uses and how to reach it.</summary>
    public sealed record StorageSettings(StorageProvider Provider, string ConnectionString)
    {
        public const string DefaultSqliteConnection = "Data Source=GamblerBot.db;";

        public static StorageSettings Default { get; } = new(StorageProvider.Sqlite, DefaultSqliteConnection);

        public bool Enabled => Provider != StorageProvider.None;

        /// <summary>
        /// Settings from the provider name the settings screen stores. SQLite without a connection
        /// string uses the default database file. So does a database type the bot does not support
        /// (see <see cref="IsSupported"/>): its connection string means nothing to SQLite.
        /// </summary>
        public static StorageSettings From(string? providerName, string? connectionString)
        {
            StorageProvider provider = ParseProvider(providerName);
            if (!IsSupported(providerName) || (provider == StorageProvider.Sqlite && string.IsNullOrWhiteSpace(connectionString)))
                connectionString = DefaultSqliteConnection;
            return new StorageSettings(provider, connectionString ?? "");
        }

        /// <summary>
        /// The provider for a stored name. The settings screen has saved several spellings over
        /// time ("SQLite"/"Sqlite", "MSSQL"/"SQLServer", "MySql"/"MySQL", "PostGres"), so any case is accepted.
        /// </summary>
        public static StorageProvider ParseProvider(string? name) => name?.Trim().ToLowerInvariant() switch
        {
            "none" => StorageProvider.None,
            "mssql" or "sqlserver" => StorageProvider.SqlServer,
            "mysql" or "mariadb" => StorageProvider.MySql,
            "postgres" or "postgresql" or "npgsql" => StorageProvider.PostgreSql,
            _ => StorageProvider.Sqlite,
        };

        /// <summary>
        /// Whether the bot can use the stored provider name. MongoDB, which older versions offered but
        /// never supported, is not. No name at all is SQLite, as it always was.
        /// </summary>
        public static bool IsSupported(string? name)
            => string.IsNullOrWhiteSpace(name) || ParseProvider(name) != StorageProvider.Sqlite || name.Trim().Equals("sqlite", StringComparison.OrdinalIgnoreCase);

        /// <summary>A context for this database, with its own type's migrations.</summary>
        public BotContext CreateContext() => Provider switch
        {
            StorageProvider.SqlServer => new SqlServerBotContext(this),
            StorageProvider.MySql => new MySqlBotContext(this),
            StorageProvider.PostgreSql => new PostgresBotContext(this),
            _ => new BotContext(this),
        };

        /// <summary>The connection string the EF tools use: never connected to.</summary>
        internal const string DesignTimeConnection = "Server=design-time;Database=GamblerBot";

        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, ServerVersion> mySqlVersions = new();

        /// <summary>
        /// The MariaDB or MySQL version, which the provider writes its SQL for: asked of the server once
        /// per connection string. The EF tools get MariaDB 10.11 without connecting.
        /// </summary>
        ServerVersion MySqlVersion() => ConnectionString == DesignTimeConnection
            ? new MariaDbServerVersion(new Version(10, 11, 0))
            : mySqlVersions.GetOrAdd(ConnectionString, ServerVersion.AutoDetect);

        internal void Configure(DbContextOptionsBuilder options)
        {
            switch (Provider)
            {
                case StorageProvider.SqlServer: options.UseSqlServer(ConnectionString); break;
                case StorageProvider.MySql: options.UseMySql(ConnectionString, MySqlVersion()); break;
                case StorageProvider.PostgreSql: options.UseNpgsql(ConnectionString); break;
                case StorageProvider.None:
                    throw new InvalidOperationException("Bet storage is turned off.");
                default: options.UseSqlite(ConnectionString).AddInterceptors(SqlitePragmas.Instance); break;
            }
        }

        /// <summary>
        /// Prepares what Entity Framework only sets up once per run, so that opening the database is quicker
        /// afterwards. Uses an empty database in memory, never the user's. Can run on any thread.
        /// </summary>
        public static void WarmUp()
        {
            using var db = new BotContext(new StorageSettings(StorageProvider.Sqlite, "Data Source=:memory:"));
            db.Database.OpenConnection();
            db.Database.GetPendingMigrations();
            _ = db.Model;
        }

        /// <summary>
        /// One-time database setup: applies migrations and, for SQLite, switches the file to
        /// write-ahead logging. WAL lets the bet history and charts read while bets are written,
        /// and commits without rewriting a rollback journal file each time.
        /// </summary>
        public void Initialise()
        {
            using BotContext db = CreateContext();
            if (db is ServerBotContext)
                RefuseSqliteLayout(db.Database.GetAppliedMigrations());
            // creating tables can take a while on a slow disk; bet saving keeps the default timeout
            db.Database.SetCommandTimeout(TimeSpan.FromMinutes(5));
            db.Database.Migrate();
            if (Provider == StorageProvider.Sqlite)
            {
                db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;");
            }
        }

        /// <summary>
        /// Stops before migrating a server database that an older version set up with the SQLite
        /// migrations: its columns have SQLite types (amounts as text, flags as integers), and the
        /// server migrations would fail partway trying to create its tables again.
        /// </summary>
        internal static void RefuseSqliteLayout(IEnumerable<string> appliedMigrations)
        {
            if (!appliedMigrations.Intersect(SqliteMigrationIds.Value).Any())
                return;
            throw new InvalidOperationException(
                "This database was set up by an older version of the bot with the SQLite table layout, which this database type cannot use. " +
                "Point bet storage at a new, empty database. The old one is left as it is.");
        }

        static readonly Lazy<HashSet<string>> SqliteMigrationIds = new(() =>
        {
            using var db = new BotContext(new StorageSettings(StorageProvider.Sqlite, "Data Source=:memory:"));
            return db.Database.GetMigrations().ToHashSet();
        });

        /// <summary>The SQLite database file, or null for other providers or an in-memory database.</summary>
        public string? SqliteFile
        {
            get
            {
                if (Provider != StorageProvider.Sqlite)
                    return null;
                var builder = new SqliteConnectionStringBuilder(ConnectionString);
                return builder.Mode == SqliteOpenMode.Memory || builder.DataSource is "" or ":memory:" ? null : builder.DataSource;
            }
        }
    }
}
