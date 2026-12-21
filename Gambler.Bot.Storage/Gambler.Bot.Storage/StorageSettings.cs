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
        /// Settings from the provider name the settings screen stores. Unknown names fall back to
        /// SQLite, and SQLite without a connection string uses the default database file.
        /// </summary>
        public static StorageSettings From(string? providerName, string? connectionString)
        {
            StorageProvider provider = ParseProvider(providerName);
            if (provider == StorageProvider.Sqlite && string.IsNullOrWhiteSpace(connectionString))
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
            "mysql" => StorageProvider.MySql,
            "postgres" or "postgresql" or "npgsql" => StorageProvider.PostgreSql,
            _ => StorageProvider.Sqlite,
        };

        public BotContext CreateContext() => new(this);

        internal void Configure(DbContextOptionsBuilder options)
        {
            switch (Provider)
            {
                case StorageProvider.SqlServer: options.UseSqlServer(ConnectionString); break;
                case StorageProvider.MySql: options.UseMySQL(ConnectionString); break;
                case StorageProvider.PostgreSql: options.UseNpgsql(ConnectionString); break;
                case StorageProvider.None:
                    throw new InvalidOperationException("Bet storage is turned off.");
                default: options.UseSqlite(ConnectionString).AddInterceptors(SqlitePragmas.Instance); break;
            }
        }

        /// <summary>
        /// One-time database setup: applies migrations and, for SQLite, switches the file to
        /// write-ahead logging. WAL lets the bet history and charts read while bets are written,
        /// and commits without rewriting a rollback journal file each time.
        /// </summary>
        public void Initialise()
        {
            using BotContext db = CreateContext();
            db.Database.Migrate();
            if (Provider == StorageProvider.Sqlite)
            {
                db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;");
            }
        }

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
