using Gambler.Bot.Core.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gambler.Bot.Storage.Tests;

/// <summary>
/// Each database type's migrations, checked without a server: the model matches them, and they
/// script the bot's tables with that database's own types.
/// </summary>
public class ProviderMigrationsTests
{
    public static TheoryData<string> ServerContexts => new() { nameof(SqlServerBotContext), nameof(MySqlBotContext), nameof(PostgresBotContext) };

    // the parameterless constructors: the design-time settings, never connected
    static BotContext Create(string context) => context switch
    {
        nameof(SqlServerBotContext) => new SqlServerBotContext(),
        nameof(MySqlBotContext) => new MySqlBotContext(),
        nameof(PostgresBotContext) => new PostgresBotContext(),
        _ => throw new ArgumentOutOfRangeException(nameof(context)),
    };

    static string Script(BotContext db) => db.GetService<IMigrator>().GenerateScript();

    static readonly string[] Tables = { "Sites", "Users", "Seeds", "Currencies", "Sessions", "DiceBets", "LimboBets", "CrashBets", "HiLoBets", "PlinkoBets", "RouletteBets", "TwistBets" };

    [Theory]
    [MemberData(nameof(ServerContexts))]
    public void TheModel_MatchesItsMigrations(string context)
    {
        using BotContext db = Create(context);

        Assert.False(db.Database.HasPendingModelChanges(), $"{context}: the model has changed since its last migration; add one (see ProviderContexts.cs).");
    }

    [Fact]
    public void Sqlite_TheModel_MatchesItsMigrations()
    {
        using var db = new BotContext(new StorageSettings(StorageProvider.Sqlite, "Data Source=:memory:"));

        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Theory]
    [MemberData(nameof(ServerContexts))]
    public void EachServerDatabase_HasItsOwnMigrations(string context)
    {
        using BotContext db = Create(context);
        var sqlite = new BotContext(new StorageSettings(StorageProvider.Sqlite, "Data Source=:memory:")).Database.GetMigrations();

        Assert.NotEmpty(db.Database.GetMigrations());
        Assert.Empty(db.Database.GetMigrations().Intersect(sqlite));
    }

    [Theory]
    [MemberData(nameof(ServerContexts))]
    public void TheScript_CreatesEveryTable(string context)
    {
        using BotContext db = Create(context);

        string script = Script(db);

        foreach (string table in Tables)
            Assert.Matches($@"CREATE TABLE [`""\[]?{table}[`""\]]?", script);
    }

    [Theory]
    [InlineData(nameof(SqlServerBotContext), "decimal(38,12)", "bit")]
    [InlineData(nameof(MySqlBotContext), "decimal(38,12)", "tinyint(1)")]
    [InlineData(nameof(PostgresBotContext), "numeric(38,12)", "boolean")]
    public void AmountsKeepTheirPlaces_AndFlagsAreBooleans(string context, string amount, string flag)
    {
        using BotContext db = Create(context);

        string script = Script(db);

        Assert.Contains(amount, script);
        Assert.Contains(flag, script);
        Assert.DoesNotContain("decimal(18,2)", script);
    }

    [Fact]
    public void Postgres_StoresLocalTimes()
    {
        using BotContext db = Create(nameof(PostgresBotContext));

        string script = Script(db);

        Assert.Contains("timestamp without time zone", script);
        Assert.DoesNotContain("timestamp with time zone", script);
    }

    [Theory]
    [InlineData(StorageProvider.Sqlite, typeof(BotContext))]
    [InlineData(StorageProvider.SqlServer, typeof(SqlServerBotContext))]
    [InlineData(StorageProvider.MySql, typeof(MySqlBotContext))]
    [InlineData(StorageProvider.PostgreSql, typeof(PostgresBotContext))]
    public void CreateContext_PicksTheDatabaseTypesContext(StorageProvider provider, Type expected)
    {
        // creating a context does not connect, so any connection string will do
        string connection = provider == StorageProvider.Sqlite ? "Data Source=:memory:" : StorageSettings.DesignTimeConnection;

        using BotContext db = new StorageSettings(provider, connection).CreateContext();

        Assert.Equal(expected, db.GetType());
    }

    [Fact]
    public void AServerDatabase_SetUpWithTheSqliteLayout_IsRefused()
    {
        var e = Assert.Throws<InvalidOperationException>(() =>
            StorageSettings.RefuseSqliteLayout(new[] { "20240529095648_MigratedToEf", "20260524150547_LimboPayout" }));

        Assert.Contains("new, empty database", e.Message);
    }

    [Fact]
    public void ANewOrOwnServerDatabase_IsAccepted()
    {
        using BotContext db = Create(nameof(SqlServerBotContext));

        StorageSettings.RefuseSqliteLayout(Array.Empty<string>());
        StorageSettings.RefuseSqliteLayout(db.Database.GetMigrations());
    }
}
