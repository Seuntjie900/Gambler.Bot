using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.HiLo;
using Gambler.Bot.Common.Games.Dice;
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
