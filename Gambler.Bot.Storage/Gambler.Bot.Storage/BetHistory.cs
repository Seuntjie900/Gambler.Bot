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
        /// <param name="filter">Which bets to show, or null for all of them.</param>
        /// <param name="match">
        /// A further condition the database cannot check. It reads every bet the filter lets through, so it is
        /// slower; the bets are still not held in memory.
        /// </param>
        public BetPage GetPage(Games game, string? site, int pageIndex, int pageSize, BetFilter? filter = null, Func<Bet, bool>? match = null)
        {
            if (pageSize < 1)
                throw new ArgumentOutOfRangeException(nameof(pageSize), "A page holds at least one bet.");
            using BotContext db = settings.CreateContext();
            IQueryable<Bet>? query = Query(db, game);
            if (query == null)
                return new BetPage(Array.Empty<Bet>(), 0, pageSize, 0);
            if (filter != null)
                query = filter.Apply(db, query);
            if (site != null)
                query = query.Where(b => b.Site == site);
            if (match != null)
                return GetMatchingPage(query.OrderByDescending(b => (double)b.Date).AsEnumerable().Where(match), Math.Max(0, pageIndex), pageSize);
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

        static BetPage GetMatchingPage(IEnumerable<Bet> bets, int pageIndex, int pageSize)
        {
            // keep the page asked for and the last one seen, as the number of matches is only known at the end
            var page = new List<Bet>();
            var last = new List<Bet>();
            int total = 0;
            foreach (Bet bet in bets)
            {
                int index = total++ / pageSize;
                if ((total - 1) % pageSize == 0)
                    last.Clear();
                last.Add(bet);
                if (index == pageIndex)
                    page.Add(bet);
            }
            int lastPage = Math.Max(0, (total - 1) / pageSize);
            return pageIndex > lastPage ? new BetPage(last, lastPage, pageSize, total) : new BetPage(page, pageIndex, pageSize, total);
        }

        /// <summary>Every server seed the sites have revealed, by its hash.</summary>
        public Dictionary<string, string> RevealedSeeds()
        {
            using BotContext db = settings.CreateContext();
            return db.Seeds.AsNoTracking().Where(s => s.ServerSeed != "").Select(s => new { s.ServerHash, s.ServerSeed }).ToDictionary(s => s.ServerHash, s => s.ServerSeed);
        }

        /// <summary>Stores a server seed a site revealed. The bets made with it have its hash.</summary>
        public void SaveSeed(SeedDetails seed)
        {
            if (string.IsNullOrEmpty(seed.ServerHash) || string.IsNullOrEmpty(seed.ServerSeed))
                throw new ArgumentException("A revealed seed needs its hash and the seed itself.", nameof(seed));
            using BotContext db = settings.CreateContext();
            SeedDetails? stored = db.Seeds.Find(seed.ServerHash);
            if (stored == null)
            {
                // these columns do not allow null
                db.Seeds.Add(new SeedDetails
                {
                    ServerHash = seed.ServerHash,
                    ServerSeed = seed.ServerSeed,
                    ClientSeed = seed.ClientSeed ?? "",
                    PreviousServer = seed.PreviousServer ?? "",
                    PreviousClient = seed.PreviousClient ?? "",
                    PreviousHash = seed.PreviousHash ?? "",
                    Nonce = seed.Nonce,
                });
            }
            else
                stored.ServerSeed = seed.ServerSeed;
            db.SaveChanges();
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
