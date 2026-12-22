using Gambler.Bot.Common.Games;
using Gambler.Bot.Core.Storage;
using Gambler.Bot.Strategies.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Gambler.Bot.Storage
{
    /// <summary>
    /// Saves bets and stats on a background task, in batches: whatever has queued up since the
    /// last write goes into one transaction, through a fresh <see cref="BotContext"/>. The bot
    /// never waits for the database, and a fast bot gets fewer, larger transactions.
    /// </summary>
    public sealed class BetWriter : IBetStore
    {
        /// <summary>The most items written in one transaction.</summary>
        public const int MaxBatch = 500;

        readonly Func<BotContext> _createContext;
        readonly ILogger? _logger;
        readonly Channel<object> _queue = Channel.CreateUnbounded<object>(new UnboundedChannelOptions { SingleReader = true });
        // stats are saved as snapshots, so the id the database gives the first one is copied back to the bot's stats
        readonly ConditionalWeakTable<SessionStats, StatsId> _statsIds = new();
        readonly Task _worker;

        public BetWriter(StorageSettings settings, ILogger? logger = null) : this(settings.CreateContext, logger)
        {
        }

        public BetWriter(Func<BotContext> createContext, ILogger? logger = null)
        {
            _createContext = createContext ?? throw new ArgumentNullException(nameof(createContext));
            _logger = logger;
            _worker = Task.Run(RunAsync);
        }

        public event EventHandler<StoreErrorEventArgs>? Error;

        /// <summary>Bets and stats written so far.</summary>
        public long Written => Interlocked.Read(ref _written);
        long _written;

        /// <summary>Transactions so far.</summary>
        public long Batches => Interlocked.Read(ref _batches);
        long _batches;

        public void Save(Bet bet)
        {
            if (bet != null)
                Enqueue(bet);
        }

        public void Save(SessionStats stats)
        {
            if (stats != null)
                Enqueue(new StatsSave(stats, stats.Snapshot()));
        }

        public Task FlushAsync(CancellationToken cancellationToken = default)
        {
            var flush = new Flush();
            if (!_queue.Writer.TryWrite(flush))
                return Task.CompletedTask; // closed: everything has been written already
            return flush.Done.Task.WaitAsync(cancellationToken);
        }

        public async ValueTask DisposeAsync()
        {
            _queue.Writer.TryComplete();
            await _worker.ConfigureAwait(false);
        }

        void Enqueue(object item)
        {
            if (!_queue.Writer.TryWrite(item))
                _logger?.LogWarning("The bet store is closed; {Item} was not saved.", item.GetType().Name);
        }

        async Task RunAsync()
        {
            var batch = new List<object>();
            var flushes = new List<Flush>();
            ChannelReader<object> reader = _queue.Reader;
            while (await reader.WaitToReadAsync().ConfigureAwait(false))
            {
                while (batch.Count < MaxBatch && reader.TryRead(out object? item))
                {
                    if (item is Flush flush)
                        flushes.Add(flush);
                    else
                        batch.Add(item);
                }
                if (batch.Count > 0)
                    Write(batch);
                batch.Clear();
                // a flush is answered only once everything queued before it is written
                foreach (Flush flush in flushes)
                    flush.Done.TrySetResult();
                flushes.Clear();
            }
        }

        void Write(List<object> items)
        {
            try
            {
                WriteBatch(items);
                Interlocked.Add(ref _written, items.Count);
            }
            catch (Exception batchError)
            {
                // one bad item (a bet id the site sent twice, say) must not lose the rest: write them one at a time
                _logger?.LogWarning(batchError, "Saving {Count} items together failed; saving them one at a time.", items.Count);
                foreach (object item in items)
                {
                    try
                    {
                        WriteBatch(new List<object> { item });
                        Interlocked.Increment(ref _written);
                    }
                    catch (Exception e)
                    {
                        string message = $"Could not save {Describe(item)}: {Innermost(e).Message}";
                        _logger?.LogError(e, "{Message}", message);
                        Error?.Invoke(this, new StoreErrorEventArgs(message, e));
                    }
                }
            }
        }

        void WriteBatch(List<object> items)
        {
            using BotContext db = _createContext();
            var betIds = new HashSet<(Type, string?)>();
            var inserted = new List<(StatsSave Save, SessionStats Row)>();
            // the latest snapshot of each stats object in this batch is enough
            var latestStats = new Dictionary<SessionStats, StatsSave>(ReferenceEqualityComparer.Instance);
            foreach (object item in items)
            {
                switch (item)
                {
                    case Bet bet:
                        // the same bet twice in one batch would make EF refuse the whole batch
                        if (betIds.Add((bet.GetType(), bet.BetID)))
                            db.Add(bet);
                        else
                            _logger?.LogWarning("Bet {BetID} was queued twice; saved once.", bet.BetID);
                        break;
                    case StatsSave stats:
                        latestStats[stats.Original] = stats;
                        break;
                }
            }
            foreach (StatsSave stats in latestStats.Values)
            {
                int id = _statsIds.TryGetValue(stats.Original, out StatsId? known) ? known.Value : stats.Original.SessionStatsId;
                stats.Snapshot.SessionStatsId = id;
                if (id > 0)
                    db.Update(stats.Snapshot);
                else
                {
                    db.Add(stats.Snapshot);
                    inserted.Add((stats, stats.Snapshot));
                }
            }
            db.SaveChanges();
            Interlocked.Increment(ref _batches);
            foreach (var (save, row) in inserted)
            {
                _statsIds.AddOrUpdate(save.Original, new StatsId(row.SessionStatsId));
                save.Original.SessionStatsId = row.SessionStatsId;
            }
        }

        static string Describe(object item) => item switch
        {
            Bet bet => $"{bet.Game} bet {bet.BetID}",
            StatsSave => "the session stats",
            _ => item.GetType().Name,
        };

        static Exception Innermost(Exception e)
        {
            while (e.InnerException != null)
                e = e.InnerException;
            return e;
        }

        sealed record StatsSave(SessionStats Original, SessionStats Snapshot);

        sealed class StatsId(int value)
        {
            public int Value { get; } = value;
        }

        sealed class Flush
        {
            public TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }
}
