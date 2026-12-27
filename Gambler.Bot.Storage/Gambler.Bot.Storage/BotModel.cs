using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.HiLo;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.Plinko;
using Gambler.Bot.Common.Games.Roulette;
using Gambler.Bot.Common.Games.Twist;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Storage;
using Gambler.Bot.Strategies.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gambler.Bot.Storage
{
    // The database layout, in one place: tables, keys, what is not stored and how users link to sites.
    // Column types and required columns follow EF's conventions from the entity classes. The entity
    // classes keep their [Key]/[NotMapped] attributes for other users of the Common package; these
    // say the same thing, and the migrations check this model matches.

    sealed class SiteDetailsMap : IEntityTypeConfiguration<SiteDetails>
    {
        public void Configure(EntityTypeBuilder<SiteDetails> site)
        {
            site.ToTable("Sites");
            site.HasKey(s => s.name);
            site.Ignore(s => s.Name);          // the same value as name
            site.Ignore(s => s.GameSettings);  // per-game settings come from the site at run time
        }
    }

    sealed class SeedDetailsMap : IEntityTypeConfiguration<SeedDetails>
    {
        public void Configure(EntityTypeBuilder<SeedDetails> seed)
        {
            seed.ToTable("Seeds");
            seed.HasKey(s => s.ServerHash);
        }
    }

    sealed class CurrencyMap : IEntityTypeConfiguration<Currency>
    {
        public void Configure(EntityTypeBuilder<Currency> currency)
        {
            currency.ToTable("Currencies");
            currency.HasKey(c => c.Symbol);
        }
    }

    sealed class UserMap : IEntityTypeConfiguration<User>
    {
        public void Configure(EntityTypeBuilder<User> user)
        {
            user.ToTable("Users");
            user.HasKey(u => u.UserId);
            user.HasOne(u => u.Site).WithMany().HasForeignKey("Sitename");
        }
    }

    sealed class SessionStatsMap : IEntityTypeConfiguration<SessionStats>
    {
        public void Configure(EntityTypeBuilder<SessionStats> session)
        {
            session.ToTable("Sessions");
            session.HasKey(s => s.SessionStatsId);
            session.Ignore(s => s.RunningTimeSpan); // RunningTime in milliseconds is stored
            session.Ignore(s => s.IsRunning);
            session.Ignore(s => s.HasLuck);
            session.Ignore(s => s.Streaks);
            session.Ignore(s => s.MissedOppositeHits);
            session.Ignore(s => s.ProfitSinceSeedReset);
            session.Ignore(s => s.OppositeWins);
        }
    }

    /// <summary>Every game's bets: one table per game, keyed by the site's bet id.</summary>
    abstract class BetMap<TBet>(string table) : IEntityTypeConfiguration<TBet> where TBet : Bet
    {
        public virtual void Configure(EntityTypeBuilder<TBet> bet)
        {
            bet.ToTable(table);
            bet.HasKey(b => b.BetID);
            bet.Ignore(b => b.DateValue); // Date, as a decimal epoch, is stored
        }
    }

    sealed class DiceBetMap() : BetMap<DiceBet>("DiceBets");
    sealed class LimboBetMap() : BetMap<LimboBet>("LimboBets");
    sealed class CrashBetMap() : BetMap<CrashBet>("CrashBets");
    sealed class HiLoBetMap() : BetMap<HiLoBet>("HiLoBets");
    sealed class PlinkoBetMap() : BetMap<PlinkoBet>("PlinkoBets");
    sealed class RouletteBetMap() : BetMap<RouletteBet>("RouletteBets");
    sealed class TwistBetMap() : BetMap<TwistBet>("TwistBets");
}
