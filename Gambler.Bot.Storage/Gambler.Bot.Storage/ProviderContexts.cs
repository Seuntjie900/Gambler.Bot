using Gambler.Bot.Core.Storage;
using Microsoft.EntityFrameworkCore;

namespace Gambler.Bot.Storage
{
    // Each database type has its own migrations, made for its own column types: EF finds a context's
    // migrations by the context type. SQLite uses BotContext itself and keeps the original migrations,
    // so existing SQLite databases carry on unchanged.
    //
    // To add a migration after changing the model, run from Gambler.Bot.Storage/Gambler.Bot.Storage:
    //   dotnet ef migrations add <Name> --context BotContext           --output-dir Migrations
    //   dotnet ef migrations add <Name> --context SqlServerBotContext  --output-dir Migrations/SqlServer --namespace Gambler.Bot.Storage.Migrations.SqlServer
    //   dotnet ef migrations add <Name> --context MySqlBotContext      --output-dir Migrations/MySql     --namespace Gambler.Bot.Storage.Migrations.MySql
    //   dotnet ef migrations add <Name> --context PostgresBotContext   --output-dir Migrations/Postgres  --namespace Gambler.Bot.Storage.Migrations.Postgres
    // The parameterless constructors are for those tools; they never connect.

    /// <summary>
    /// The server databases. Amounts are stored as decimal(38,12): the default (18,2) would round crypto
    /// amounts away. .NET decimals hold 28 digits, and the drivers scale each value to the column, so
    /// 12 places leave 16 digits for whole amounts.
    /// </summary>
    public abstract class ServerBotContext : BotContext
    {
        protected ServerBotContext(StorageSettings settings) : base(settings)
        {
        }

        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            configurationBuilder.Properties<decimal>().HavePrecision(38, 12);
            base.ConfigureConventions(configurationBuilder);
        }
    }

    public sealed class SqlServerBotContext : ServerBotContext
    {
        public SqlServerBotContext() : this(new StorageSettings(StorageProvider.SqlServer, StorageSettings.DesignTimeConnection))
        {
        }

        public SqlServerBotContext(StorageSettings settings) : base(settings)
        {
        }
    }

    public sealed class MySqlBotContext : ServerBotContext
    {
        public MySqlBotContext() : this(new StorageSettings(StorageProvider.MySql, StorageSettings.DesignTimeConnection))
        {
        }

        public MySqlBotContext(StorageSettings settings) : base(settings)
        {
        }
    }

    public sealed class PostgresBotContext : ServerBotContext
    {
        // the bot records local times (DateTime.Now); Npgsql only writes UTC times to "with time zone" columns
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        {
            configurationBuilder.Properties<DateTime>().HaveColumnType("timestamp without time zone");
            base.ConfigureConventions(configurationBuilder);
        }

        public PostgresBotContext() : this(new StorageSettings(StorageProvider.PostgreSql, "Host=design-time;Database=GamblerBot"))
        {
        }

        public PostgresBotContext(StorageSettings settings) : base(settings)
        {
        }
    }
}
