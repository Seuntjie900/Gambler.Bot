using Microsoft.Data.SqlClient;
using MySqlConnector;
using Npgsql;

namespace Gambler.Bot.Storage.Tests
{
    public class ConnectionFormTests
    {
        static readonly ConnectionFields Filled = new("db.example", "bets", "bot", "p;w=1'\"");

        [Theory]
        [InlineData(StorageProvider.SqlServer)]
        [InlineData(StorageProvider.MySql)]
        [InlineData(StorageProvider.PostgreSql)]
        public void ANewForm_IsValidOnceFilledIn_AndReadsBackTheSame(StorageProvider provider)
        {
            var form = new ConnectionForm(provider, null);
            Assert.NotNull(form.Validate());

            form.Fields = Filled;

            Assert.Null(form.Validate());
            var reopened = new ConnectionForm(provider, form.ConnectionString());
            Assert.Equal(Filled, reopened.Fields);
            Assert.False(reopened.Changed);
        }

        [Theory]
        [InlineData(StorageProvider.SqlServer)]
        [InlineData(StorageProvider.MySql)]
        [InlineData(StorageProvider.PostgreSql)]
        public void EditingASavedConnection_ChangesOnlyThatField(StorageProvider provider)
        {
            string saved = new ConnectionForm(provider, null) { Fields = Filled }.ConnectionString();

            var form = new ConnectionForm(provider, saved);
            form.Fields = form.Fields with { Server = "other.example" };

            Assert.True(form.Changed);
            Assert.Equal(Filled with { Server = "other.example" }, new ConnectionForm(provider, form.ConnectionString()).Fields);
        }

        [Theory]
        [InlineData(StorageProvider.Sqlite, "Data Source=C:\\x\\GamblerBot.db;")]
        [InlineData(StorageProvider.SqlServer, "Server=x; Database=y; UID=u; pwd=p; TrustServerCertificate=true")]
        [InlineData(StorageProvider.PostgreSql, "Host=x;Database=y;Username=u;Password=p")]
        public void AnUntouchedForm_GivesBackExactlyTheSavedString(StorageProvider provider, string saved)
        {
            var form = new ConnectionForm(provider, saved);

            Assert.False(form.Changed);
            Assert.Equal(saved, form.ConnectionString());
        }

        [Fact]
        public void OptionsWithoutAField_SurviveAnEdit()
        {
            var form = new ConnectionForm(StorageProvider.SqlServer, "Server=x;Database=y;User Id=u;Password=p;TrustServerCertificate=true");
            form.Fields = form.Fields with { Password = "q" };

            var result = new SqlConnectionStringBuilder(form.ConnectionString());
            Assert.True(result.TrustServerCertificate);
            Assert.Equal("q", result.Password);
        }

        [Fact]
        public void AWindowsLogin_NeedsNoUsername_AndSwitchesOffWhenOneIsGiven()
        {
            var form = new ConnectionForm(StorageProvider.SqlServer, "Server=x;Database=y;Integrated Security=true");
            form.Fields = form.Fields with { Server = "z" };
            Assert.Null(form.Validate());
            Assert.True(new SqlConnectionStringBuilder(form.ConnectionString()).IntegratedSecurity);

            form.Fields = form.Fields with { Username = "u", Password = "p" };
            Assert.False(new SqlConnectionStringBuilder(form.ConnectionString()).IntegratedSecurity);
        }

        [Fact]
        public void AServerMayHaveAPort()
        {
            var fields = Filled with { Server = "db.example:5555" };
            string mySql = new ConnectionForm(StorageProvider.MySql, null) { Fields = fields }.ConnectionString();
            string postgres = new ConnectionForm(StorageProvider.PostgreSql, null) { Fields = fields }.ConnectionString();

            Assert.Equal(5555u, new MySqlConnectionStringBuilder(mySql).Port);
            Assert.Equal(5555, new NpgsqlConnectionStringBuilder(postgres).Port);
            Assert.Equal(fields, new ConnectionForm(StorageProvider.MySql, mySql).Fields);
            Assert.Equal(fields, new ConnectionForm(StorageProvider.PostgreSql, postgres).Fields);
        }

        [Fact]
        public void PostgresSettingsWrittenWithSqlServerKeywords_AreReadAndRepaired()
        {
            var form = new ConnectionForm(StorageProvider.PostgreSql, "Data Source=x;Initial Catalog=y;User Id=u;Password=p;persist security info=true;");
            Assert.Equal(new ConnectionFields("x", "y", "u", "p"), form.Fields);

            form.Fields = form.Fields with { Server = "z" };
            Assert.Equal("z", new NpgsqlConnectionStringBuilder(form.ConnectionString()).Host);
        }

        [Fact]
        public void Sqlite_StartsWithTheDefaultFile_AndNeedsOne()
        {
            var form = new ConnectionForm(StorageProvider.Sqlite, null, new ConnectionFields(Database: "a.db"));
            Assert.False(form.Changed);
            Assert.Equal("a.db", StorageSettings.From("SQLite", form.ConnectionString()).SqliteFile);

            form.Fields = new ConnectionFields(Database: " ");
            Assert.NotNull(form.Validate());
        }

        [Fact]
        public void AnUnreadableSavedString_GivesABlankForm()
        {
            Assert.Equal(new ConnectionFields(), new ConnectionForm(StorageProvider.SqlServer, "not a connection string").Fields);
        }
    }
}
