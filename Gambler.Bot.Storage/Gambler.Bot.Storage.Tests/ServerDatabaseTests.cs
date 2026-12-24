using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Core.Storage;
using Gambler.Bot.Strategies.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Gambler.Bot.Storage.Tests;

// Tests against real database servers. Each runs only when its server's connection string (without a
// database name) is in an environment variable; otherwise it shows as skipped. Each test makes its own
// database and drops it afterwards. For example, with Docker:
//   docker run -d -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD=<pw> -p 14330:1433 mcr.microsoft.com/mssql/server:2022-latest
//     GB_TEST_SQLSERVER = Server=127.0.0.1,14330;User Id=sa;Password=<pw>;TrustServerCertificate=True
//   docker run -d -e MARIADB_ROOT_PASSWORD=<pw> -p 33060:3306 mariadb:11.4   (or MYSQL_ROOT_PASSWORD and mysql:8.4)
//     GB_TEST_MYSQL     = Server=127.0.0.1;Port=33060;User=root;Password=<pw>
//   docker run -d -e POSTGRES_PASSWORD=<pw> -p 54320:5432 postgres:17
//     GB_TEST_POSTGRES  = Host=127.0.0.1;Port=54320;Username=postgres;Password=<pw>

public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute() { if (ServerDb.Connection(StorageProvider.SqlServer) == null) Skip = "Set GB_TEST_SQLSERVER to run against SQL Server."; }
}

public sealed class MySqlFactAttribute : FactAttribute
{
    public MySqlFactAttribute() { if (ServerDb.Connection(StorageProvider.MySql) == null) Skip = "Set GB_TEST_MYSQL to run against MariaDB or MySQL."; }
}

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute() { if (ServerDb.Connection(StorageProvider.PostgreSql) == null) Skip = "Set GB_TEST_POSTGRES to run against Postgres."; }
}

/// <summary>A new, empty database on a test server, dropped afterwards.</summary>
public sealed class ServerDb : IDisposable
{
    public static string? Connection(StorageProvider provider) => Environment.GetEnvironmentVariable(provider switch
    {
        StorageProvider.SqlServer => "GB_TEST_SQLSERVER",
        StorageProvider.MySql => "GB_TEST_MYSQL",
        StorageProvider.PostgreSql => "GB_TEST_POSTGRES",
        _ => throw new ArgumentOutOfRangeException(nameof(provider)),
    });

    public ServerDb(StorageProvider provider)
    {
        string name = "gbtest_" + Guid.NewGuid().ToString("N")[..12];
        string server = Connection(provider) ?? throw new InvalidOperationException("No test server for " + provider);
        Settings = new StorageSettings(provider, server.TrimEnd(';') + ";Database=" + name);
    }

    public StorageSettings Settings { get; }

    public void Dispose()
    {
        using BotContext db = Settings.CreateContext();
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(5)); // dropping the tables is slow on a slow disk
        db.Database.EnsureDeleted();
    }
}

/// <summary>What every server database must do; one subclass per server.</summary>
public abstract class ServerDatabaseTests
{
    protected abstract StorageProvider Provider { get; }

    protected void Initialise_CreatesTheTables_AndCanRunAgain()
    {
        using var server = new ServerDb(Provider);

        server.Settings.Initialise();
        server.Settings.Initialise(); // a second start finds nothing to do

        using BotContext db = server.Settings.CreateContext();
        Assert.Equal(db.Database.GetMigrations(), db.Database.GetAppliedMigrations());
        Assert.Equal(0, db.DiceBets.Count());
        Assert.Equal(0, db.Sessions.Count());
    }

    protected async Task BetsAndSessions_ComeBackExactly()
    {
        using var server = new ServerDb(Provider);
        server.Settings.Initialise();
        new BetHistory(server.Settings).RegisterSites(new[] { TestDb.Site("site") });
        var errors = new List<string>();

        DiceBet dice = TestDb.Dice();
        dice.TotalAmount = 0.00000123m;
        dice.Profit = -0.00000123m;
        dice.Roll = 60.12m;
        dice.Chance = 49.5m;
        dice.Nonce = long.MaxValue / 2;
        LimboBet limbo = TestDb.Limbo();
        limbo.TotalAmount = 1234567890123456.123456789012m; // the most a column holds: 16 whole digits, 12 places
        var session = new SessionStats { Bets = 2, Profit = 0.000000000001m, StartTime = DateTime.Now, EndTime = DateTime.Now.AddMinutes(1), RunningTime = 60000 };

        await using (var writer = new BetWriter(server.Settings))
        {
            writer.Error += (s, e) => errors.Add(e.Message);
            writer.Save(dice);
            writer.Save(limbo);
            writer.Save(session);
            await writer.FlushAsync();
        }

        Assert.Empty(errors);
        var history = new BetHistory(server.Settings);
        var savedDice = Assert.IsType<DiceBet>(Assert.Single(history.GetPage(Games.Dice, "site", 0, 10).Bets));
        Assert.Equal(0.00000123m, savedDice.TotalAmount);
        Assert.Equal(-0.00000123m, savedDice.Profit);
        Assert.Equal(60.12m, savedDice.Roll);
        Assert.Equal(dice.Nonce, savedDice.Nonce);
        Assert.True(savedDice.High);
        Assert.True(savedDice.IsWin);
        Assert.Equal(dice.Date, savedDice.Date);
        var savedLimbo = Assert.IsType<LimboBet>(Assert.Single(history.GetPage(Games.Limbo, "site", 0, 10).Bets));
        Assert.Equal(1234567890123456.123456789012m, savedLimbo.TotalAmount);

        using BotContext db = server.Settings.CreateContext();
        SessionStats savedSession = db.Sessions.AsNoTracking().Single();
        Assert.Equal(0.000000000001m, savedSession.Profit);
        Assert.Equal(60000, savedSession.RunningTime);
        Assert.True((savedSession.StartTime - session.StartTime).Duration() < TimeSpan.FromMilliseconds(1), "the start time is kept to the millisecond");
    }

    protected async Task History_PagesNewestFirst()
    {
        using var server = new ServerDb(Provider);
        server.Settings.Initialise();
        DateTime start = DateTime.Now;
        await using (var writer = new BetWriter(server.Settings))
        {
            for (int i = 0; i < 25; i++)
                writer.Save(TestDb.Dice("site", start.AddSeconds(i), id: $"page-{i:00}"));
            writer.Save(TestDb.Dice("other", start.AddSeconds(100)));
            await writer.FlushAsync();
        }

        BetPage first = new BetHistory(server.Settings).GetPage(Games.Dice, "site", 0, 10);
        BetPage last = new BetHistory(server.Settings).GetPage(Games.Dice, "site", 99, 10);

        Assert.Equal(25, first.TotalCount);
        Assert.Equal(3, first.PageCount);
        Assert.Equal(new[] { "page-24", "page-23", "page-22" }, first.Bets.Take(3).Select(b => b.BetID));
        Assert.Equal(2, last.PageIndex);
        Assert.Equal(new[] { "page-04", "page-03", "page-02", "page-01", "page-00" }, last.Bets.Select(b => b.BetID));
    }

    protected void ADatabaseFromTheOldSqliteLayout_IsRefused_AndLeftAlone()
    {
        using var server = new ServerDb(Provider);
        server.Settings.Initialise();
        using (BotContext db = server.Settings.CreateContext())
        {
            // what the old version left behind: the SQLite migrations recorded as applied
            string table = Quote("__EFMigrationsHistory");
            db.Database.ExecuteSqlRaw($"INSERT INTO {table} ({Quote("MigrationId")}, {Quote("ProductVersion")}) VALUES ({{0}}, {{1}})",
                "20260524150547_LimboPayout", "9.0.6");
        }

        var e = Assert.Throws<InvalidOperationException>(() => server.Settings.Initialise());

        Assert.Contains("new, empty database", e.Message);
        using BotContext after = server.Settings.CreateContext();
        Assert.Contains("20260524150547_LimboPayout", after.Database.GetAppliedMigrations());
    }

    string Quote(string name) => Provider switch
    {
        StorageProvider.SqlServer => $"[{name}]",
        StorageProvider.MySql => $"`{name}`",
        _ => $"\"{name}\"",
    };
}

public sealed class SqlServerDatabaseTests : ServerDatabaseTests
{
    protected override StorageProvider Provider => StorageProvider.SqlServer;
    [SqlServerFact] public void Initialise_CreatesTheTables() => Initialise_CreatesTheTables_AndCanRunAgain();
    [SqlServerFact] public Task BetsAndSessions_RoundTrip() => BetsAndSessions_ComeBackExactly();
    [SqlServerFact] public Task History_Pages() => History_PagesNewestFirst();
    [SqlServerFact] public void OldSqliteLayout_IsRefused() => ADatabaseFromTheOldSqliteLayout_IsRefused_AndLeftAlone();
}

public sealed class MySqlDatabaseTests : ServerDatabaseTests
{
    protected override StorageProvider Provider => StorageProvider.MySql;
    [MySqlFact] public void Initialise_CreatesTheTables() => Initialise_CreatesTheTables_AndCanRunAgain();
    [MySqlFact] public Task BetsAndSessions_RoundTrip() => BetsAndSessions_ComeBackExactly();
    [MySqlFact] public Task History_Pages() => History_PagesNewestFirst();
    [MySqlFact] public void OldSqliteLayout_IsRefused() => ADatabaseFromTheOldSqliteLayout_IsRefused_AndLeftAlone();
}

public sealed class PostgresDatabaseTests : ServerDatabaseTests
{
    protected override StorageProvider Provider => StorageProvider.PostgreSql;
    [PostgresFact] public void Initialise_CreatesTheTables() => Initialise_CreatesTheTables_AndCanRunAgain();
    [PostgresFact] public Task BetsAndSessions_RoundTrip() => BetsAndSessions_ComeBackExactly();
    [PostgresFact] public Task History_Pages() => History_PagesNewestFirst();
    [PostgresFact] public void OldSqliteLayout_IsRefused() => ADatabaseFromTheOldSqliteLayout_IsRefused_AndLeftAlone();
}
