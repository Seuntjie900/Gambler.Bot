using Microsoft.EntityFrameworkCore;

namespace Gambler.Bot.Storage.Tests
{
    public class StorageSettingsTests
    {
        [Theory]
        [InlineData("SQLite", StorageProvider.Sqlite)]
        [InlineData("Sqlite", StorageProvider.Sqlite)]
        [InlineData("MSSQL", StorageProvider.SqlServer)]
        [InlineData("SQLServer", StorageProvider.SqlServer)]
        [InlineData("MySql", StorageProvider.MySql)]
        [InlineData("MySQL", StorageProvider.MySql)]
        [InlineData("MariaDB", StorageProvider.MySql)]
        [InlineData("PostGres", StorageProvider.PostgreSql)]
        [InlineData("None", StorageProvider.None)]
        [InlineData(" none ", StorageProvider.None)]
        [InlineData(null, StorageProvider.Sqlite)]
        [InlineData("MongoDB", StorageProvider.Sqlite)] // not supported: see IsSupported
        public void ParseProvider_AcceptsEverySpellingTheSettingsScreenSaved(string? name, StorageProvider expected)
        {
            Assert.Equal(expected, StorageSettings.ParseProvider(name));
        }

        [Theory]
        [InlineData("SQLite", true)]
        [InlineData(null, true)]
        [InlineData("", true)]
        [InlineData("PostGres", true)]
        [InlineData("None", true)]
        [InlineData("MongoDB", false)]
        public void IsSupported_KnowsWhatTheBotCanOpen(string? name, bool expected)
        {
            Assert.Equal(expected, StorageSettings.IsSupported(name));
        }

        [Fact]
        public void AnUnsupportedType_NeverHandsItsConnectionStringToSqlite()
        {
            var settings = StorageSettings.From("MongoDB", "Data Source=mongo.example;Initial Catalog=bets");

            Assert.Equal(StorageSettings.Default, settings);
        }

        [Fact]
        public void WarmUp_WorksAndLeavesNoDatabaseFile()
        {
            string[] before = Directory.GetFiles(Environment.CurrentDirectory);

            StorageSettings.WarmUp();

            Assert.Equal(before, Directory.GetFiles(Environment.CurrentDirectory));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("  ")]
        public void Sqlite_WithoutConnectionString_UsesTheDefaultFile(string? connection)
        {
            var settings = StorageSettings.From("SQLite", connection);

            Assert.Equal(StorageSettings.DefaultSqliteConnection, settings.ConnectionString);
            Assert.Equal("GamblerBot.db", settings.SqliteFile);
        }

        [Fact]
        public void OtherProviders_KeepTheirConnectionString()
        {
            var settings = StorageSettings.From("MSSQL", "Server=x;Database=y");

            Assert.Equal(StorageProvider.SqlServer, settings.Provider);
            Assert.Equal("Server=x;Database=y", settings.ConnectionString);
            Assert.Null(settings.SqliteFile);
        }

        [Fact]
        public void None_IsDisabled_AndCannotMakeAContext()
        {
            var settings = StorageSettings.From("None", null);

            Assert.False(settings.Enabled);
            using var db = settings.CreateContext();
            Assert.Throws<InvalidOperationException>(() => db.Database.GetDbConnection());
        }

        [Fact]
        public void InMemorySqlite_HasNoFile()
        {
            Assert.Null(StorageSettings.From("SQLite", "Data Source=:memory:").SqliteFile);
        }

        [Fact]
        public void Initialise_AppliesEveryMigration_AndTheModelMatchesThem()
        {
            using var test = new TestDb();
            using var db = test.Settings.CreateContext();

            Assert.Empty(db.Database.GetPendingMigrations());
            Assert.False(db.Database.HasPendingModelChanges());
        }

        [Fact]
        public void Initialise_TurnsOnWriteAheadLogging()
        {
            using var test = new TestDb();
            using var db = test.Settings.CreateContext();

            Assert.Equal("wal", Pragma(db, "journal_mode"));
        }

        [Fact]
        public void EveryConnection_UsesNormalSync_AndWaitsWhenBusy()
        {
            using var test = new TestDb();
            using var db = test.Settings.CreateContext();

            Assert.Equal("1", Pragma(db, "synchronous")); // NORMAL
            Assert.Equal("5000", Pragma(db, "busy_timeout"));
        }

        [Fact]
        public void Initialise_TwiceIsHarmless()
        {
            using var test = new TestDb();

            test.Settings.Initialise();

            Assert.Equal(0, test.Count<Common.Games.Dice.DiceBet>());
        }

        static string Pragma(DbContext db, string name)
        {
            var connection = db.Database.GetDbConnection();
            db.Database.OpenConnection();
            using var command = connection.CreateCommand();
            command.CommandText = $"PRAGMA {name};";
            return Convert.ToString(command.ExecuteScalar())!.ToLowerInvariant();
        }
    }
}
