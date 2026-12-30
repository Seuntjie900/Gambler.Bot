using Gambler.Bot.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace Gambler.Bot.Notifications
{
    /// <summary>A notification that was given up on. <paramref name="Repeated"/>: the same problem as last time.</summary>
    public sealed record NotificationFailure(string Provider, string Message, bool Repeated);

    /// <summary>
    /// Sends notifications in the background. <see cref="Send"/> only queues, so it never holds up or
    /// stops betting. Each provider has its own queue, so a slow or dead one does not hold up the others.
    /// </summary>
    public sealed class NotificationDispatcher
    {
        /// <summary>How many notifications wait for a provider; after that the oldest are dropped.</summary>
        public const int QueueSize = 20;
        /// <summary>The most limited notifications a minute, whatever they are about.</summary>
        public const int MaxPerMinute = 20;
        const int Attempts = 3;
        static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(5);

        readonly object gate = new();
        readonly Action<NotificationFailure> failed;
        readonly Func<DateTime> now;
        readonly Func<TimeSpan, Task> delay;
        readonly TimeSpan sendTimeout;
        readonly Dictionary<string, Topic> topics = new();
        readonly Queue<DateTime> recent = new();
        List<Target> targets = new();

        sealed class Topic
        {
            public DateTime Sent;
            public int Skipped;
        }

        /// <param name="failed">Told about every notification that could not be delivered, on a background thread.</param>
        /// <param name="sendTimeout">How long one attempt may take, whatever the provider does; 20 seconds if not given.</param>
        public NotificationDispatcher(Action<NotificationFailure> failed, TimeSpan? sendTimeout = null, Func<DateTime>? now = null, Func<TimeSpan, Task>? delay = null)
        {
            this.failed = failed ?? throw new ArgumentNullException(nameof(failed));
            this.sendTimeout = sendTimeout ?? TimeSpan.FromSeconds(20);
            this.now = now ?? (() => DateTime.UtcNow);
            this.delay = delay ?? Task.Delay;
        }

        /// <summary>The least time between two notifications about the same thing.</summary>
        public TimeSpan MinInterval { get; set; } = TimeSpan.FromMinutes(1);

        public bool HasProviders
        {
            get { lock (gate) return targets.Count > 0; }
        }

        /// <summary>Replaces the providers. The previous ones still send what they had queued.</summary>
        public void SetProviders(IEnumerable<INotificationProvider> providers)
        {
            List<Target> replacements = providers.Select(p => new Target(this, p)).ToList(), previous;
            lock (gate)
            {
                previous = targets;
                targets = replacements;
            }
            previous.ForEach(t => t.Complete());
        }

        /// <summary>
        /// Queues a notification for every provider. Never waits and never throws. Returns false if it
        /// was held back by the rate limit, or if there are no providers.
        /// </summary>
        /// <param name="about">Notifications about the same thing share a limit, such as one trigger's.</param>
        /// <param name="limited">False for rare, important ones that must not be held back.</param>
        /// <param name="compose">Makes the title and message. Only called if it will be sent.</param>
        public bool Send(string about, bool limited, Func<(string Title, string Message)> compose)
        {
            try
            {
                int skipped = 0;
                List<Target> receivers;
                lock (gate)
                {
                    if (targets.Count == 0 || (limited && !Allowed(about, out skipped)))
                        return false;
                    receivers = targets;
                }
                (string title, string message) = compose();
                if (skipped > 0)
                    message = $"{message.TrimEnd()}\n(+{skipped} more since the last notification)";
                foreach (Target target in receivers)
                    target.Queue(title, message);
                return true;
            }
            catch (Exception e)
            {
                Report(new NotificationFailure("Notification", e.Message, false));
                return false;
            }
        }

        bool Allowed(string about, out int skipped)
        {
            DateTime time = now();
            while (recent.Count > 0 && time - recent.Peek() >= TimeSpan.FromMinutes(1))
                recent.Dequeue();
            bool known = topics.TryGetValue(about, out Topic? topic);
            topic ??= topics[about] = new Topic();
            skipped = topic.Skipped;
            if ((known && time - topic.Sent < MinInterval) || recent.Count >= MaxPerMinute)
            {
                topic.Skipped++;
                return false;
            }
            topic.Sent = time;
            topic.Skipped = 0;
            recent.Enqueue(time);
            return true;
        }

        /// <summary>Stops taking notifications and waits, up to <paramref name="limit"/>, for the queued ones to be sent.</summary>
        public async Task CloseAsync(TimeSpan limit)
        {
            List<Target> closing;
            lock (gate)
            {
                closing = targets;
                targets = new List<Target>();
            }
            closing.ForEach(t => t.Complete());
            await Task.WhenAny(Task.WhenAll(closing.Select(t => t.Sending)), Task.Delay(limit)).ConfigureAwait(false);
        }

        void Report(NotificationFailure failure)
        {
            try { failed(failure); }
            catch { } // whoever shows the failure must not end the queue, or betting
        }

        /// <summary>A provider with its queue.</summary>
        sealed class Target
        {
            readonly NotificationDispatcher owner;
            readonly INotificationProvider provider;
            readonly Channel<(string Title, string Message)> queue = Channel.CreateBounded<(string, string)>(
                new BoundedChannelOptions(QueueSize) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
            string? lastProblem;

            public Target(NotificationDispatcher owner, INotificationProvider provider)
            {
                this.owner = owner;
                this.provider = provider;
                Sending = Task.Run(SendQueued);
            }

            public Task Sending { get; }

            public void Queue(string title, string message) => queue.Writer.TryWrite((title, message));

            public void Complete() => queue.Writer.TryComplete();

            async Task SendQueued()
            {
                await foreach ((string title, string message) in queue.Reader.ReadAllAsync().ConfigureAwait(false))
                {
                    string? problem = await TrySend(title, message).ConfigureAwait(false);
                    if (problem != null)
                        owner.Report(new NotificationFailure(provider.Name, problem, problem == lastProblem));
                    lastProblem = problem;
                }
            }

            /// <summary>Sends, trying again after passing problems. Returns the last problem, or null if it was sent.</summary>
            async Task<string?> TrySend(string title, string message)
            {
                for (int attempt = 1; ; attempt++)
                {
                    string problem;
                    TimeSpan wait = TimeSpan.FromSeconds(attempt == 1 ? 5 : 30);
                    using var timeout = new CancellationTokenSource(owner.sendTimeout);
                    try
                    {
                        // also gives up on a provider that ignores the token
                        await Task.Run(() => provider.SendAsync(title, message, timeout.Token)).WaitAsync(timeout.Token).ConfigureAwait(false);
                        return null;
                    }
                    catch (NotificationException e)
                    {
                        problem = e.Message;
                        if (!e.CanRetry)
                            return problem;
                        if (e.RetryAfter > wait)
                            wait = e.RetryAfter.Value;
                    }
                    catch (OperationCanceledException)
                    {
                        problem = $"{provider.Name} did not answer in time.";
                    }
                    catch (Exception e)
                    {
                        Exception cause = e.GetBaseException();
                        return cause == e ? e.Message : $"{e.Message} {cause.Message}";
                    }
                    if (attempt == Attempts || wait > LongestWait)
                        return problem;
                    await owner.delay(wait).ConfigureAwait(false);
                }
            }
        }
    }
}
