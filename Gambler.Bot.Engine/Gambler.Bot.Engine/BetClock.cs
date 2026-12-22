using System;
using System.Threading;
using System.Threading.Tasks;

namespace Gambler.Bot.Engine
{
    /// <summary>The time and waiting, for the betting session, so tests can run without real delays.</summary>
    public interface IBetClock
    {
        DateTime UtcNow { get; }

        /// <summary>Waits; throws <see cref="OperationCanceledException"/> if cancelled.</summary>
        Task Delay(TimeSpan delay, CancellationToken cancellationToken);
    }

    public sealed class SystemBetClock : IBetClock
    {
        public static readonly SystemBetClock Instance = new();

        public DateTime UtcNow => DateTime.UtcNow;

        public Task Delay(TimeSpan delay, CancellationToken cancellationToken) => Task.Delay(delay, cancellationToken);
    }
}
