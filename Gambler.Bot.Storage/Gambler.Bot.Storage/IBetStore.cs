using Gambler.Bot.Common.Games;
using Gambler.Bot.Strategies.Helpers;

namespace Gambler.Bot.Storage
{
    /// <summary>
    /// Where the bot records what it does. Saving never blocks the caller: bets and stats are
    /// queued and written in the background, so a slow disk or database cannot slow betting down.
    /// </summary>
    public interface IBetStore : IAsyncDisposable
    {
        /// <summary>Queues a placed bet to be saved.</summary>
        void Save(Bet bet);

        /// <summary>Queues a snapshot of the session stats to be saved (inserted the first time, updated after).</summary>
        void Save(SessionStats stats);

        /// <summary>Completes once everything queued before the call has been written (or failed).</summary>
        Task FlushAsync(CancellationToken cancellationToken = default);

        /// <summary>Raised on the writer's thread when something could not be saved. The store keeps going.</summary>
        event EventHandler<StoreErrorEventArgs>? Error;
    }

    public sealed class StoreErrorEventArgs(string message, Exception? exception) : EventArgs
    {
        public string Message { get; } = message;
        public Exception? Exception { get; } = exception;
    }

    /// <summary>The store used when bet storage is turned off: it saves nothing.</summary>
    public sealed class NullBetStore : IBetStore
    {
        public static NullBetStore Instance { get; } = new();

        public event EventHandler<StoreErrorEventArgs>? Error { add { } remove { } }

        public void Save(Bet bet) { }
        public void Save(SessionStats stats) { }
        public Task FlushAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
