using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.HiLo;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Helpers;
using Microsoft.Data.Sqlite;

namespace Gambler.Bot.Storage.Tests
{
    /// <summary>A fresh SQLite database file, migrated, deleted afterwards.</summary>
    public sealed class TestDb : IDisposable
    {
        public TestDb(bool initialise = true)
        {
            File = Path.Combine(Path.GetTempPath(), $"gambler-bot-test-{Guid.NewGuid():N}.db");
            Settings = StorageSettings.From("SQLite", $"Data Source={File}");
            if (initialise)
                Settings.Initialise();
        }

        public string File { get; }
        public StorageSettings Settings { get; }

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            foreach (string path in new[] { File, File + "-wal", File + "-shm" })
            {
                try { System.IO.File.Delete(path); } catch (IOException) { }
            }
        }

        static int _next;

        public static DiceBet Dice(string site = "site", DateTime? at = null, string? id = null) => new()
        {
            BetID = id ?? NextId(),
            Guid = Guid.NewGuid().ToString(),
            Site = site,
            Currency = "btc",
            TotalAmount = 1,
            Chance = 49.5m,
            High = true,
            Roll = 60,
            IsWin = true,
            Profit = 1,
            DateValue = at ?? DateTime.Now,
        };

        public static LimboBet Limbo(string site = "site") => new()
        {
            BetID = NextId(),
            Guid = Guid.NewGuid().ToString(),
            Site = site,
            Currency = "btc",
            TotalAmount = 1,
            Payout = 2,
            Result = 3,
            DateValue = DateTime.Now,
        };

        public static CrashBet Crash(string site = "site") => new()
        {
            BetID = NextId(),
            Guid = Guid.NewGuid().ToString(),
            Site = site,
            Currency = "btc",
            TotalAmount = 1,
            Payout = 2,
            DateValue = DateTime.Now,
        };

        public static HiLoBet HiLo(string site = "site") => new()
        {
            BetID = NextId(),
            Guid = Guid.NewGuid().ToString(),
            Site = site,
            Currency = "btc",
            TotalAmount = 1,
            High = true,
            Chance = 84.6m,
            Card = 3,
            Result = 12,
            DateValue = DateTime.Now,
        };

        public static SiteDetails Site(string name) => new()
        {
            name = name,
            siteurl = "https://" + name,
            Currencies = new[] { "btc" },
            Games = new[] { "Dice" },
        };

        static string NextId() => "bet-" + Interlocked.Increment(ref _next);

        public int Count<T>() where T : Bet
        {
            using var db = Settings.CreateContext();
            return db.Set<T>().Count();
        }
    }
}
