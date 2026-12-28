using System;
using System.Threading;
using System.Threading.Tasks;

namespace Gambler.Bot.Interfaces
{
    /// <summary>
    /// Delivers a notification to a service outside the bot. To add one, implement this and describe it
    /// in <see cref="Notifications.NotificationServices.All"/>; settings and sending follow from that.
    /// </summary>
    public interface INotificationProvider
    {
        /// <summary>The name the user knows the service by.</summary>
        string Name { get; }

        /// <summary>
        /// Delivers one notification. Throws if that fails, preferably a
        /// <see cref="NotificationException"/>: its message is logged and shown.
        /// </summary>
        Task SendAsync(string title, string message, CancellationToken cancellationToken);
    }

    /// <summary>A notification could not be delivered. The message must never contain a token or a secret address.</summary>
    public sealed class NotificationException : Exception
    {
        public NotificationException(string message, bool canRetry = false, TimeSpan? retryAfter = null) : base(message)
        {
            CanRetry = canRetry;
            RetryAfter = retryAfter;
        }

        /// <summary>True for passing problems, such as a service that is busy or cannot be reached.</summary>
        public bool CanRetry { get; }

        /// <summary>How long the service asked to wait, if it did.</summary>
        public TimeSpan? RetryAfter { get; }
    }
}
