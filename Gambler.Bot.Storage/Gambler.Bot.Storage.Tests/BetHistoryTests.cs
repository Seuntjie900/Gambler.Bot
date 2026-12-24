using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.HiLo;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Gambler.Bot.Storage.Tests
{
    public class BetHistoryTests : IDisposable
    {
        readonly TestDb test = new();
        readonly BetHistory history;

        public BetHistoryTests() => history = new BetHistory(test.Settings);

        public void Dispose() => test.Dispose();

        void Store(params Bet[] bets)
        {
            using var db = test.Settings.CreateContext();
            db.AddRange(bets);
            db.SaveChanges();
        }

        [Fact]
        public void GetPage_NewestFirst_OnlyTheSite()
        {
            var start = new DateTime(2026, 1, 1);
            Store(Enumerable.Range(0, 25).Select(i => (Bet)TestDb.Dice("a", start.AddMinutes(i))).Append(TestDb.Dice("b", start)).ToArray());

            BetPage first = history.GetPage(Games.Dice, "a", 0, 10);
            BetPage last = history.GetPage(Games.Dice, "a", 2, 10);

            Assert.Equal(25, first.TotalCount);
            Assert.Equal(3, first.PageCount);
            Assert.Equal(10, first.Bets.Count);
            Assert.Equal(start.AddMinutes(24), first.Bets[0].DateValue, TimeSpan.FromSeconds(1));
            Assert.All(first.Bets, b => Assert.Equal("a", b.Site));
            Assert.Equal(5, last.Bets.Count);
            Assert.Equal(start, last.Bets[^1].DateValue, TimeSpan.FromSeconds(1));
        }

        [Fact]
        public void GetPage_PastTheEnd_GivesTheLastPage()
        {
            Store(TestDb.Dice(), TestDb.Dice(), TestDb.Dice());

            BetPage page = history.GetPage(Games.Dice, "site", 99, 2);

            Assert.Equal(1, page.PageIndex);
            Assert.Single(page.Bets);
        }

        [Fact]
        public void GetPage_BeforeTheStart_GivesTheFirstPage()
        {
            Store(TestDb.Dice());

            Assert.Equal(0, history.GetPage(Games.Dice, "site", -3, 10).PageIndex);
        }

        [Fact]
        public void GetPage_NoBets_IsEmpty()
        {
            BetPage page = history.GetPage(Games.Dice, "site", 0, 10);

            Assert.Empty(page.Bets);
            Assert.Equal(0, page.TotalCount);
            Assert.Equal(0, page.PageCount);
        }

        [Fact]
        public void GetPage_WithoutASite_GivesEverySite()
        {
            Store(TestDb.Dice("a"), TestDb.Dice("b"));

            Assert.Equal(2, history.GetPage(Games.Dice, null, 0, 10).TotalCount);
        }

        [Theory]
        [InlineData(Games.RangeDice)]
        [InlineData(Games.Boom)]
        public void GetPage_GameNotStored_IsEmpty(Games game)
        {
            Assert.Empty(history.GetPage(game, "site", 0, 10).Bets);
        }

        [Fact]
        public void GetPage_OtherGames()
        {
            Store(TestDb.Limbo(), TestDb.Crash(), TestDb.HiLo());

            Assert.Single(history.GetPage(Games.Limbo, "site", 0, 10).Bets);
            Assert.Single(history.GetPage(Games.Crash, "site", 0, 10).Bets);
            var hilo = Assert.IsType<HiLoBet>(Assert.Single(history.GetPage(Games.HiLo, "site", 0, 10).Bets));
            Assert.Equal((true, 3, 12), (hilo.High, hilo.Card, hilo.Result));
        }

        [Fact]
        public void GetPage_RejectsAnEmptyPageSize()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => history.GetPage(Games.Dice, "site", 0, 0));
        }

        string[] Find(BetFilter filter, Games game = Games.Dice) => history.GetPage(game, "site", 0, 50, filter).Bets.Select(b => b.BetID).Order().ToArray();

        static DiceBet Dice(string id, Action<DiceBet> set, DateTime? at = null)
        {
            DiceBet bet = TestDb.Dice(at: at, id: id);
            set(bet);
            return bet;
        }

        [Theory]
        [InlineData(BetField.BetId, "FIND", "find-me")]
        [InlineData(BetField.Amount, "0.00000012", "amount")]
        [InlineData(BetField.Chance, "33.3", "chance")]
        [InlineData(BetField.Roll, "12.34", "roll")]
        [InlineData(BetField.Profit, "-0.5", "profit")]
        [InlineData(BetField.ClientSeed, "lient-X", "client")]
        [InlineData(BetField.ServerSeed, "server-x", "server")]
        [InlineData(BetField.ServerHash, "abcdef", "hash")]
        [InlineData(BetField.Amount, "find", null)]
        [InlineData(BetField.Any, "nothing like it", null)]
        public void Filter_FindsByField(BetField field, string text, string? expected)
        {
            Store(
                Dice("find-me", b => { }),
                Dice("amount", b => b.TotalAmount = 0.00000012m),
                Dice("chance", b => b.Chance = 33.30m),
                Dice("roll", b => b.Roll = 12.34m),
                Dice("profit", b => b.Profit = -0.50m),
                Dice("client", b => b.ClientSeed = "client-x"),
                Dice("server", b => b.ServerSeed = "server-x"),
                Dice("hash", b => b.ServerHash = "00ABCDEF00"));
            string[] ids = expected == null ? Array.Empty<string>() : new[] { expected };

            Assert.Equal(ids, Find(new BetFilter { Field = field, Text = text }));
            if (field != BetField.Amount || expected != null)
                Assert.Equal(ids, Find(new BetFilter { Field = BetField.Any, Text = text }));
        }

        [Fact]
        public void Filter_DaysAreInclusive()
        {
            var day = new DateTime(2026, 5, 10);
            Store(Dice("before", b => { }, day.AddSeconds(-1)), Dice("start", b => { }, day), Dice("end", b => { }, day.AddDays(1).AddSeconds(-1)), Dice("after", b => { }, day.AddDays(1)));

            Assert.Equal(new[] { "end", "start" }, Find(new BetFilter { From = day.AddHours(5), To = day }));
        }

        [Fact]
        public void Filter_HighAndWin()
        {
            Store(Dice("a", b => { b.High = true; b.IsWin = false; }), Dice("b", b => { b.High = false; b.IsWin = true; }));
            Store(TestDb.Limbo());

            Assert.Equal(new[] { "a" }, Find(new BetFilter { High = true }));
            Assert.Equal(new[] { "b" }, Find(new BetFilter { High = false }));
            Assert.Equal(new[] { "b" }, Find(new BetFilter { Win = true }));
            Assert.Empty(Find(new BetFilter { High = true, Win = true }));
            Assert.Empty(Find(new BetFilter { High = true }, Games.Limbo));
        }

        [Fact]
        public void Filter_OtherGames_UseTheirOwnColumns()
        {
            Store(TestDb.Limbo(), TestDb.HiLo(), TestDb.Crash());

            Assert.Single(Find(new BetFilter { Field = BetField.Roll, Text = "3" }, Games.Limbo));
            Assert.Single(Find(new BetFilter { Field = BetField.Chance, Text = "2" }, Games.Limbo));
            Assert.Single(Find(new BetFilter { Field = BetField.Roll, Text = "12" }, Games.HiLo));
            Assert.Empty(Find(new BetFilter { Field = BetField.ClientSeed, Text = "x" }, Games.Crash));
            Assert.Single(Find(new BetFilter { Text = "bet-" }, Games.Crash));
        }

        [Theory]
        [InlineData(0, 0, 3)]
        [InlineData(1, 1, 2)]
        [InlineData(9, 1, 2)]
        [InlineData(-1, 0, 3)]
        public void Match_PagesTheMatchesOnly(int asked, int page, int count)
        {
            var start = new DateTime(2026, 1, 1);
            Store(Enumerable.Range(0, 10).Select(i => (Bet)Dice("m" + i, b => b.Roll = i, start.AddMinutes(i))).ToArray());

            BetPage result = history.GetPage(Games.Dice, "site", asked, 3, null, b => ((DiceBet)b).Roll % 2 == 0);

            Assert.Equal((5, page, count), (result.TotalCount, result.PageIndex, result.Bets.Count));
            Assert.Equal(page == 0 ? "m8" : "m2", result.Bets[0].BetID);
        }

        [Fact]
        public void RevealedSeeds_AreStoredOnce_AndSearchable()
        {
            Store(Dice("a", b => b.ServerHash = "hash-1"), Dice("b", b => b.ServerHash = "hash-2"));
            history.SaveSeed(new SeedDetails { ServerHash = "hash-1", ServerSeed = "old" });
            history.SaveSeed(new SeedDetails { ServerHash = "hash-1", ServerSeed = "revealed" });

            Assert.Equal(new Dictionary<string, string> { ["hash-1"] = "revealed" }, history.RevealedSeeds());
            Assert.Equal(new[] { "a" }, Find(new BetFilter { Field = BetField.ServerSeed, Text = "reveal" }));
            Assert.Throws<ArgumentException>(() => history.SaveSeed(new SeedDetails { ServerHash = "hash-2" }));
        }

        [Fact]
        public void PageCount_RoundsUp()
        {
            Assert.Equal(3, new BetPage(Array.Empty<Bet>(), 0, 10, 21).PageCount);
            Assert.Equal(2, new BetPage(Array.Empty<Bet>(), 0, 10, 20).PageCount);
            Assert.Equal(0, new BetPage(Array.Empty<Bet>(), 0, 0, 20).PageCount);
        }

        [Fact]
        public void RegisterSites_AddsOnlyMissingSites()
        {
            Assert.Equal(2, history.RegisterSites(new[] { TestDb.Site("a"), TestDb.Site("b") }));
            Assert.Equal(1, history.RegisterSites(new[] { TestDb.Site("a"), TestDb.Site("b"), TestDb.Site("c") }));
            Assert.Equal(0, history.RegisterSites(new[] { TestDb.Site("c"), TestDb.Site("c") }));

            using var db = test.Settings.CreateContext();
            Assert.Equal(3, db.Sites.Count());
        }

        [Fact]
        public async Task SecondLaunch_BetsAreStillSaved()
        {
            // the old code added every site on every launch: from the second launch on, that
            // failed and left the sites queued in the shared context, so every bet save failed too
            history.RegisterSites(new[] { TestDb.Site("a") });
            var secondLaunch = new BetHistory(test.Settings);
            secondLaunch.RegisterSites(new[] { TestDb.Site("a") });

            await using var writer = new BetWriter(test.Settings);
            writer.Save(TestDb.Dice());
            await writer.FlushAsync();

            Assert.Equal(1, test.Count<DiceBet>());
        }

        [Fact]
        public void Reading_DoesNotBlockWriting()
        {
            Store(Enumerable.Range(0, 50).Select(_ => (Bet)TestDb.Dice()).ToArray());
            using var reader = new Microsoft.Data.Sqlite.SqliteConnection(test.Settings.ConnectionString);
            reader.Open();
            using var transaction = reader.BeginTransaction(deferred: true);
            using var count = reader.CreateCommand();
            count.CommandText = "SELECT COUNT(*) FROM DiceBets";
            Assert.Equal(50L, count.ExecuteScalar());

            // with write-ahead logging a writer gets in while a read is open
            Store(TestDb.Dice());

            Assert.Equal(51, test.Count<DiceBet>());
        }
    }
}
