using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Strategies.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Gambler.Bot.Storage.Tests
{
    public sealed class StorageShutdownTests : IDisposable
    {
        static readonly TimeSpan Short = TimeSpan.FromMilliseconds(50);
        static readonly TimeSpan Long = TimeSpan.FromSeconds(30);

        readonly TestDb test = new();
        readonly BetWriter writer;
        readonly TaskCompletionSource inFlight = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool disconnected;

        public StorageShutdownTests() => writer = new BetWriter(test.Settings);

        public void Dispose() => test.Dispose();

        Task<StorageShutdownResult> Close(Task betting, Action disconnect, TimeSpan grace, TimeSpan disconnectLimit, Action? saveUnfinished = null)
            => StorageShutdown.RunAsync(betting, disconnect, saveUnfinished ?? (() => { }), () => writer.DisposeAsync().AsTask(), grace, disconnectLimit, Long);

        int SavedSessions()
        {
            using var db = test.Settings.CreateContext();
            return db.Sessions.AsNoTracking().Count();
        }

        [Fact]
        public async Task ABetThatFinishesInTime_IsSaved_WithoutDisconnecting()
        {
            async Task Betting()
            {
                await inFlight.Task;
                writer.Save(TestDb.Dice());
                writer.Save(new SessionStats { Bets = 1 });
            }
            var closing = Close(Betting(), () => disconnected = true, Long, Long);
            Assert.False(closing.IsCompleted);
            inFlight.SetResult();

            Assert.Equal(StorageShutdownResult.Clean, await closing);
            Assert.False(disconnected);
            Assert.Equal((1, 1), (test.Count<DiceBet>(), SavedSessions()));
        }

        [Fact]
        public async Task ALongRound_IsDisconnected_AndTheFinalStatsAreStillSaved()
        {
            async Task Betting()
            {
                try { await inFlight.Task; }
                catch (OperationCanceledException) { }
                await Task.Delay(100); // the session winds down after the disconnect
                writer.Save(new SessionStats { Bets = 3 });
            }

            var result = await Close(Betting(), () => inFlight.SetCanceled(), Short, Long);

            Assert.Equal(StorageShutdownResult.BetAbandoned, result);
            Assert.Equal(1, SavedSessions());
        }

        [Fact]
        public async Task BettingThatNeverEnds_DoesNotHoldUpClosing_AndSavesWhatIsKnown()
        {
            var result = await Close(inFlight.Task, () => { }, Short, Short, () => writer.Save(new SessionStats { Bets = 2 }));

            Assert.Equal(StorageShutdownResult.BettingStuck, result);
            Assert.Equal(1, SavedSessions());
        }

        [Fact]
        public async Task FailuresInBettingOrDisconnecting_StillCloseTheStore()
        {
            writer.Save(TestDb.Dice());

            Assert.Equal(StorageShutdownResult.Clean, await Close(Task.FromException(new Exception("bet")), () => { }, Long, Long));
            Assert.Equal(1, test.Count<DiceBet>());
        }

        [Fact]
        public async Task ADisconnectThatThrows_IsIgnored()
        {
            var result = await Close(inFlight.Task, () => { inFlight.SetResult(); throw new Exception("socket"); }, Short, Long);

            Assert.Equal(StorageShutdownResult.BetAbandoned, result);
        }
    }
}
