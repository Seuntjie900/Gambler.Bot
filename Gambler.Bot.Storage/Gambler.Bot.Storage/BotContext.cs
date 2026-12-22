using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.HiLo;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.Plinko;
using Gambler.Bot.Common.Games.Roulette;
using Gambler.Bot.Common.Games.Twist;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Storage;
using Gambler.Bot.Strategies.Helpers;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

// The namespace is kept so the existing migrations, which name this type, keep working.
namespace Gambler.Bot.Core.Storage
{
    /// <summary>
    /// The bot's database. Short-lived: create one per unit of work (a batch of bets, a query)
    /// with <see cref="StorageSettings.CreateContext"/>, and dispose it.
    /// </summary>
    public class BotContext : DbContext
    {
        public DbSet<SiteDetails> Sites { get; set; }
        public DbSet<User> Users { get; set; }
        public DbSet<SeedDetails> Seeds { get; set; }
        public DbSet<Currency> Currencies { get; set; }
        public DbSet<SessionStats> Sessions { get; set; }
        public DbSet<DiceBet> DiceBets { get; set; }
        public DbSet<LimboBet> LimboBets { get; set; }
        public DbSet<CrashBet> CrashBets { get; set; }
        public DbSet<HiLoBet> HiLoBets { get; set; }
        public DbSet<PlinkoBet> PlinkoBets { get; set; }
        public DbSet<RouletteBet> RouletteBets { get; set; }
        public DbSet<TwistBet> TwistBets { get; set; }

        /// <summary>Used by the EF tools (migrations): the default SQLite database.</summary>
        public BotContext() : this(StorageSettings.Default)
        {
        }

        public BotContext(StorageSettings settings)
        {
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        public StorageSettings Settings { get; }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            Settings.Configure(optionsBuilder);
            base.OnConfiguring(optionsBuilder);
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.ApplyConfigurationsFromAssembly(typeof(BotContext).Assembly); // see BotModel.cs
            base.OnModelCreating(modelBuilder);
        }
    }

    public class User
    {
        // these annotations match the existing migrations: the site is optional, the user name required
        public SiteDetails? Site { get; set; }
        public string UserName { get; set; } = null!;
        [Key]
        public string UserId { get; set; } = null!;
    }
}
