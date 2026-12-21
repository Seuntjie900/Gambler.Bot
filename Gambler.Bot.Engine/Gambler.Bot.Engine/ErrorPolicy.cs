using Gambler.Bot.Helpers;
using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Events;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using System;
using System.Collections.Generic;

namespace Gambler.Bot.Engine
{
    /// <summary>Why a bet or site action failed.</summary>
    public sealed record BetFailure(ErrorType Type, string Message)
    {
        public static BetFailure Unknown(string? message = null) => new(ErrorType.Unknown, message ?? "The bet could not be placed.");
    }

    /// <summary>
    /// Decides what to do about an error: the strategy may handle it itself (programmer mode's
    /// error callback), otherwise the user's per-error-type setting applies. Also holds the retry
    /// limits for failed bets.
    /// </summary>
    public sealed class ErrorPolicy
    {
        /// <summary>Errors from placing a bet. The others come from site actions (withdraw, tip, ...).</summary>
        public static readonly IReadOnlyCollection<ErrorType> BettingErrors = new HashSet<ErrorType>
        {
            ErrorType.BalanceTooLow, ErrorType.BetMismatch, ErrorType.InvalidBet, ErrorType.BetTooLow,
            ErrorType.NotImplemented, ErrorType.Other, ErrorType.Unknown,
        };

        readonly Func<ErrorType, ErrorActions?> _configuredAction;

        /// <param name="configuredAction">The user's action for an error type, or null if none is set.</param>
        public ErrorPolicy(Func<ErrorType, ErrorActions?>? configuredAction = null)
        {
            _configuredAction = configuredAction ?? (_ => null);
        }

        /// <summary>How many times a failed bet may be retried in a row: 0 for never, less than 0 for no limit.</summary>
        public int MaxRetries { get; init; }

        /// <summary>How long to wait before retrying a failed bet.</summary>
        public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(30);

        public static bool IsBettingError(ErrorType type) => ((HashSet<ErrorType>)BettingErrors).Contains(type);

        /// <summary>
        /// The action for this error. The strategy is asked first; if it does not handle the error
        /// the configured action applies; with none configured a betting error stops and any other
        /// error is ignored.
        /// </summary>
        public ErrorActions Resolve(BaseStrategy? strategy, BetFailure failure)
        {
            if (strategy != null)
            {
                var args = new BotErrorEventArgs(new ErrorEventArgs { Type = failure.Type, Message = failure.Message });
                strategy.OnError(args);
                if (args.Handled)
                    return args.Action;
            }
            return _configuredAction(failure.Type) ?? (IsBettingError(failure.Type) ? ErrorActions.Stop : ErrorActions.Resume);
        }

        /// <summary>
        /// The choices that make sense for an error from a site action (withdraw, tip, bank, seed
        /// reset): carry on betting, reset the strategy, or stop.
        /// </summary>
        public static readonly IReadOnlyList<ErrorActions> SiteActionChoices = new[] { ErrorActions.Resume, ErrorActions.Reset, ErrorActions.Stop };

        /// <summary>
        /// A site-action error setting as one of <see cref="SiteActionChoices"/>: anything else
        /// (retry, resume as win/loss, which only apply to bets) means carry on.
        /// </summary>
        public static ErrorActions AsSiteActionChoice(ErrorActions action)
            => action == ErrorActions.Reset || action == ErrorActions.Stop ? action : ErrorActions.Resume;

        /// <summary>
        /// The action for an error from a site action: <see cref="ErrorActions.Stop"/>,
        /// <see cref="ErrorActions.Reset"/> or <see cref="ErrorActions.Resume"/> (carry on betting).
        /// </summary>
        public ErrorActions ResolveSiteActionError(BaseStrategy? strategy, BetFailure failure)
            => AsSiteActionChoice(Resolve(strategy, failure));

        /// <summary>True if another retry is allowed after <paramref name="retriesSoFar"/> retries in a row.</summary>
        public bool CanRetry(int retriesSoFar) => MaxRetries < 0 || retriesSoFar < MaxRetries;
    }
}
