using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Storage;
using Microsoft.EntityFrameworkCore;

namespace Gambler.Bot.Storage
{
    /// <summary>One page of stored bets, newest first.</summary>
    public sealed record BetPage(IReadOnlyList<Bet> Bets, int PageIndex, int PageSize, int TotalCount)
    {
        public int PageCount => PageSize <= 0 ? 0 : (TotalCount + PageSize - 1) / PageSize;
    }

    /// <summary>
    /// Reads stored bets. Each call uses its own short-lived context and reads without
    /// tracking, so browsing history never holds bets in memory or gets in the bet writer's way.
    /// </summary>
    public sealed class BetHistory(StorageSettings settings)
    {
        public static IReadOnlyList<Games> StoredGames { get; } = new[] { Games.Dice, Games.Limbo, Games.Twist, Games.Crash, Games.HiLo, Games.Plinko, Games.Roulette };

        /// <summary>
        /// A page of a site's bets of one game, newest first. A page past the end gives the last page.
        /// Games the database does not store give an empty page.
        /// </summary>
        public BetPage GetPage(Games game, string? site, int pageIndex, int pageSize)
        {
            if (pageSize < 1)
                throw new ArgumentOutOfRangeException(nameof(pageSize), "A page holds at least one bet.");
            using BotContext db = settings.CreateContext();
            IQueryable<Bet>? query = Query(db, game);
            if (query == null)
                return new BetPage(Array.Empty<Bet>(), 0, pageSize, 0);
            if (site != null)
                query = query.Where(b => b.Site == site);
            int total = query.Count();
            int lastPage = Math.Max(0, (total - 1) / pageSize);
            pageIndex = Math.Clamp(pageIndex, 0, lastPage);
            List<Bet> bets = query
                // dates are decimals, which SQLite cannot sort on; as doubles they keep their order
                .OrderByDescending(b => (double)b.Date)
                .Skip(pageIndex * pageSize)
                .Take(pageSize)
                .ToList();
            return new BetPage(bets, pageIndex, pageSize, total);
        }

        /// <summary>The game's bets, read without tracking, or null if the game is not stored.</summary>
        public static IQueryable<Bet>? Query(BotContext db, Games game) => game switch
        {
            Games.Dice => db.DiceBets.AsNoTracking(),
            Games.Limbo => db.LimboBets.AsNoTracking(),
            Games.Twist => db.TwistBets.AsNoTracking(),
            Games.Crash => db.CrashBets.AsNoTracking(),
            Games.HiLo => db.HiLoBets.AsNoTracking(),
            Games.Plinko => db.PlinkoBets.AsNoTracking(),
            Games.Roulette => db.RouletteBets.AsNoTracking(),
            _ => null,
        };

        /// <summary>Adds the sites the database does not have yet. Returns how many were added.</summary>
        public int RegisterSites(IEnumerable<SiteDetails> sites)
        {
            using BotContext db = settings.CreateContext();
            var known = db.Sites.AsNoTracking().Select(s => s.name).ToHashSet();
            int added = 0;
            foreach (SiteDetails site in sites)
            {
                if (site?.name == null || !known.Add(site.name))
                    continue;
                db.Sites.Add(site);
                added++;
            }
            if (added > 0)
                db.SaveChanges();
            return added;
        }
    }
}
