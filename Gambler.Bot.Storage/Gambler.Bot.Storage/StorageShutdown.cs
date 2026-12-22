namespace Gambler.Bot.Storage
{
    /// <summary>
    /// The order things close in so that no bet result is lost: the bet in flight, then the store.
    /// The store stays open until betting has ended, because the last bet and the final stats are
    /// only queued then.
    /// </summary>
    public static class StorageShutdown
    {
        /// <param name="betting">Completes when betting has ended and everything it saves is queued. May fail.</param>
        /// <param name="disconnect">Drops the site connection, which makes a bet still waiting for its result give up.</param>
        /// <param name="saveUnfinished">Saves what is known when betting does not end even then.</param>
        /// <param name="closeStore">Writes what is queued and closes the store.</param>
        /// <param name="grace">
        /// How long a bet in flight may finish by itself. A crash round can take minutes, so it is not waited out.
        /// </param>
        /// <param name="disconnectLimit">How long betting may take to end once disconnected.</param>
        /// <param name="closeLimit">How long the store may take to write what is queued.</param>
        /// <returns>What happened, for the log.</returns>
        public static async Task<StorageShutdownResult> RunAsync(Task betting, Action disconnect, Action saveUnfinished, Func<Task> closeStore,
            TimeSpan grace, TimeSpan disconnectLimit, TimeSpan closeLimit)
        {
            var result = StorageShutdownResult.Clean;
            if (!await EndsWithin(betting, grace).ConfigureAwait(false))
            {
                result = StorageShutdownResult.BetAbandoned;
                // off this thread: a site's disconnect may block, or throw
                Task disconnecting = Task.Run(disconnect);
                if (!await EndsWithin(Task.WhenAll(Settled(disconnecting), Settled(betting)), disconnectLimit).ConfigureAwait(false))
                {
                    result = StorageShutdownResult.BettingStuck;
                    saveUnfinished();
                }
            }
            if (!await EndsWithin(closeStore(), closeLimit).ConfigureAwait(false))
                result = StorageShutdownResult.StoreStuck;
            return result;
        }

        static async Task<bool> EndsWithin(Task task, TimeSpan limit)
        {
            Task settled = Settled(task);
            return await Task.WhenAny(settled, Task.Delay(limit)).ConfigureAwait(false) == settled;
        }

        /// <summary>Completes when the task does, whether or not it failed.</summary>
        static Task Settled(Task task)
            => task.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    public enum StorageShutdownResult
    {
        /// <summary>Betting ended by itself and everything is written.</summary>
        Clean,
        /// <summary>The bet in flight was given up by disconnecting; everything else is written.</summary>
        BetAbandoned,
        /// <summary>Betting did not end after disconnecting; everything saved until then is written.</summary>
        BettingStuck,
        /// <summary>The store did not finish writing in time.</summary>
        StoreStuck,
    }
}
