using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Core.Storage;
using Gambler.Bot.Strategies.Helpers;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;

namespace Gambler.Bot.Storage.Tests
{
    public class BetWriterTests : IDisposable
    {
        readonly TestDb test = new();

        public void Dispose() => test.Dispose();

        [Fact]
        public async Task SavedBets_AreInTheDatabaseAfterAFlush()
        {
            await using var writer = new BetWriter(test.Settings);

            writer.Save(TestDb.Dice());
            writer.Save(TestDb.Limbo());
            writer.Save(TestDb.Crash());
            await writer.FlushAsync();

            Assert.Equal(1, test.Count<DiceBet>());
            Assert.Equal(1, test.Count<LimboBet>());
            Assert.Equal(1, test.Count<CrashBet>());
            Assert.Equal(3, writer.Written);
        }

        [Fact]
        public async Task Dispose_WritesEverythingStillQueued()
        {
            var writer = new BetWriter(test.Settings);
            for (int i = 0; i < 100; i++)
                writer.Save(TestDb.Dice());

            await writer.DisposeAsync();

            Assert.Equal(100, test.Count<DiceBet>());
        }

        [Fact]
        public async Task AfterDispose_SavingIsIgnored_AndFlushReturns()
        {
            var writer = new BetWriter(test.Settings);
            await writer.DisposeAsync();

            writer.Save(TestDb.Dice());
            await writer.FlushAsync();

            Assert.Equal(0, test.Count<DiceBet>());
        }

        [Fact]
        public void Save_IgnoresNull()
        {
            var writer = new BetWriter(test.Settings);
            writer.Save((Common.Games.Bet)null!);
            writer.Save((SessionStats)null!);
        }

        [Fact]
        public async Task Save_DoesNotWaitForTheDatabase()
        {
            using var gate = new ManualResetEventSlim(false);
            await using var writer = new BetWriter(() => { gate.Wait(); return test.Settings.CreateContext(); });

            var timer = Stopwatch.StartNew();
            for (int i = 0; i < 200; i++)
                writer.Save(TestDb.Dice());
            timer.Stop();
            gate.Set();
            await writer.FlushAsync();

            // the database was blocked the whole time, yet saving returned at once
            Assert.True(timer.ElapsedMilliseconds < 1000, $"queuing 200 bets took {timer.ElapsedMilliseconds} ms");
            Assert.Equal(200, test.Count<DiceBet>());
        }

        [Fact]
        public async Task BetsThatQueueUp_AreWrittenTogether()
        {
            using var gate = new ManualResetEventSlim(false);
            int contexts = 0;
            await using var writer = new BetWriter(() =>
            {
                if (Interlocked.Increment(ref contexts) == 1)
                    gate.Wait();
                return test.Settings.CreateContext();
            });

            writer.Save(TestDb.Dice());
            await Task.Delay(100); // the writer takes the first bet and waits on the database
            for (int i = 0; i < 300; i++)
                writer.Save(TestDb.Dice());
            gate.Set();
            await writer.FlushAsync();

            Assert.Equal(301, test.Count<DiceBet>());
            Assert.Equal(2, writer.Batches);
        }

        [Fact]
        public async Task ABatch_IsAtMostMaxBatch()
        {
            using var gate = new ManualResetEventSlim(false);
            int contexts = 0;
            await using var writer = new BetWriter(() =>
            {
                if (Interlocked.Increment(ref contexts) == 1)
                    gate.Wait();
                return test.Settings.CreateContext();
            });

            writer.Save(TestDb.Dice());
            await Task.Delay(100);
            for (int i = 0; i < BetWriter.MaxBatch + 10; i++)
                writer.Save(TestDb.Dice());
            gate.Set();
            await writer.FlushAsync();

            Assert.Equal(3, writer.Batches);
            Assert.Equal(BetWriter.MaxBatch + 11, test.Count<DiceBet>());
        }

        [Fact]
        public async Task TheSameBetTwiceInABatch_IsSavedOnce_WithoutAnError()
        {
            var errors = new List<string>();
            using var gate = new ManualResetEventSlim(false);
            await using var writer = new BetWriter(() => { gate.Wait(); return test.Settings.CreateContext(); });
            writer.Error += (s, e) => errors.Add(e.Message);
            var bet = TestDb.Dice();

            writer.Save(bet);
            writer.Save(bet);
            writer.Save(TestDb.Dice());
            gate.Set();
            await writer.FlushAsync();

            Assert.Equal(2, test.Count<DiceBet>());
            Assert.Empty(errors);
        }

        [Fact]
        public async Task ABetAlreadyStored_IsReported_AndTheRestAreStillSaved()
        {
            await using var writer = new BetWriter(test.Settings);
            var errors = new List<string>();
            writer.Error += (s, e) => errors.Add(e.Message);
            writer.Save(TestDb.Dice(id: "dup"));
            await writer.FlushAsync();

            using var gate = new ManualResetEventSlim(true);
            writer.Save(TestDb.Dice());
            writer.Save(TestDb.Dice(id: "dup"));
            writer.Save(TestDb.Dice());
            await writer.FlushAsync();

            Assert.Equal(3, test.Count<DiceBet>());
            Assert.Single(errors);
            Assert.Contains("dup", errors[0]);
        }

        [Fact]
        public async Task AFailingDatabase_IsReported_AndTheWriterKeepsGoing()
        {
            int calls = 0;
            await using var writer = new BetWriter(() =>
            {
                if (Interlocked.Increment(ref calls) <= 2) // the batch and its one-by-one retry
                    throw new InvalidOperationException("disk full");
                return test.Settings.CreateContext();
            });
            var errors = new List<string>();
            writer.Error += (s, e) => errors.Add(e.Message);

            writer.Save(TestDb.Dice());
            await writer.FlushAsync();
            writer.Save(TestDb.Dice());
            await writer.FlushAsync();

            Assert.Single(errors);
            Assert.Contains("disk full", errors[0]);
            Assert.Equal(1, test.Count<DiceBet>());
        }

        [Fact]
        public async Task Stats_AreInsertedOnce_ThenUpdated_AndTheIdIsCopiedBack()
        {
            await using var writer = new BetWriter(test.Settings);
            var stats = new SessionStats { Bets = 5, Profit = 1.5m };

            writer.Save(stats);
            await writer.FlushAsync();
            int id = stats.SessionStatsId;
            stats.Bets = 9;
            writer.Save(stats);
            await writer.FlushAsync();

            Assert.True(id > 0);
            Assert.Equal(id, stats.SessionStatsId);
            using var db = test.Settings.CreateContext();
            var row = Assert.Single(db.Sessions.AsNoTracking());
            Assert.Equal(9, row.Bets);
            Assert.Equal(1.5m, row.Profit);
        }

        [Fact]
        public async Task Stats_SavedSeveralTimesInOneBatch_KeepTheLatestValues()
        {
            using var gate = new ManualResetEventSlim(false);
            await using var writer = new BetWriter(() => { gate.Wait(); return test.Settings.CreateContext(); });
            var stats = new SessionStats();

            for (int bets = 1; bets <= 3; bets++)
            {
                stats.Bets = bets;
                writer.Save(stats);
            }
            gate.Set();
            await writer.FlushAsync();

            using var db = test.Settings.CreateContext();
            Assert.Equal(3, Assert.Single(db.Sessions.AsNoTracking()).Bets);
        }

        [Fact]
        public async Task Stats_SaveTheValuesAtTheTimeOfSaving()
        {
            using var gate = new ManualResetEventSlim(false);
            await using var writer = new BetWriter(() => { gate.Wait(); return test.Settings.CreateContext(); });
            var stats = new SessionStats { Bets = 1 };

            writer.Save(stats);
            stats.Bets = 50; // the bot carries on after asking for the save
            gate.Set();
            await writer.FlushAsync();

            using var db = test.Settings.CreateContext();
            Assert.Equal(1, Assert.Single(db.Sessions.AsNoTracking()).Bets);
        }

        [Fact]
        public async Task StatsAlreadyStored_AreUpdatedByTheirId()
        {
            int id;
            using (var db = test.Settings.CreateContext())
            {
                var existing = new SessionStats { Bets = 1 };
                db.Add(existing);
                db.SaveChanges();
                id = existing.SessionStatsId;
            }
            await using var writer = new BetWriter(test.Settings);

            writer.Save(new SessionStats { SessionStatsId = id, Bets = 7 });
            await writer.FlushAsync();

            using var check = test.Settings.CreateContext();
            Assert.Equal(7, Assert.Single(check.Sessions.AsNoTracking()).Bets);
        }

        [Fact]
        public async Task NullStore_SavesNothing()
        {
            IBetStore store = NullBetStore.Instance;
            store.Save(TestDb.Dice());
            store.Save(new SessionStats());
            await store.FlushAsync();
            await store.DisposeAsync();
        }
    }

    /// <summary>
    /// The slowdown users saw came from saving each bet in its own transaction on the betting
    /// thread. These check the store keeps up with a fast bot and holds nothing in memory.
    /// </summary>
    public class BetWriterLoadTests : IDisposable
    {
        readonly TestDb test = new();

        public void Dispose() => test.Dispose();

        [Fact]
        public async Task FiveThousandBets_QueueQuickly_AndAreAllWritten()
        {
            const int bets = 5000;
            await using var writer = new BetWriter(test.Settings);

            var queuing = Stopwatch.StartNew();
            for (int i = 0; i < bets; i++)
                writer.Save(TestDb.Dice());
            queuing.Stop();
            var writing = Stopwatch.StartNew();
            await writer.FlushAsync();
            writing.Stop();

            Assert.Equal(bets, test.Count<DiceBet>());
            Assert.True(queuing.ElapsedMilliseconds < 2000, $"queuing took {queuing.ElapsedMilliseconds} ms");
            Assert.True(writing.ElapsedMilliseconds < 60_000, $"writing took {writing.ElapsedMilliseconds} ms");
            Assert.True(writer.Batches < bets / 10, $"{writer.Batches} transactions for {bets} bets");
        }

        [Fact]
        public async Task ABotBettingSteadily_DoesNotSlowDownAsTheDatabaseGrows()
        {
            await using var writer = new BetWriter(test.Settings);
            var rounds = new List<long>();
            for (int round = 0; round < 10; round++)
            {
                var timer = Stopwatch.StartNew();
                for (int i = 0; i < 300; i++)
                {
                    writer.Save(TestDb.Dice());
                    if (i % 50 == 0)
                        await writer.FlushAsync(); // a bot that waits on the database now and then
                }
                await writer.FlushAsync();
                rounds.Add(timer.ElapsedMilliseconds);
            }

            Assert.Equal(3000, test.Count<DiceBet>());
            // later rounds take about as long as early ones; allow generous noise for slow disks
            long early = Math.Max(rounds.Take(3).Max(), 50);
            Assert.True(rounds.Skip(7).Max() < early * 5, "round times: " + string.Join(", ", rounds));
        }

        [Fact]
        public async Task WritingDoesNotHoldBetsInMemory()
        {
            await using var writer = new BetWriter(test.Settings);
            var references = new List<WeakReference>();
            for (int i = 0; i < 500; i++)
            {
                var bet = TestDb.Dice();
                references.Add(new WeakReference(bet));
                writer.Save(bet);
            }
            await writer.FlushAsync();

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            Assert.True(references.Count(r => r.IsAlive) < 10, $"{references.Count(r => r.IsAlive)} of 500 bets still alive");
        }
    }
}
