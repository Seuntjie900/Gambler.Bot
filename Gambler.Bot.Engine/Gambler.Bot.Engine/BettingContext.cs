using Gambler.Bot.Common.Games;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Gambler.Bot.Engine
{
    /// <summary>
    /// Everything <see cref="BettingPipeline"/> needs to process a bet. The owner keeps it current
    /// (e.g. when the user swaps strategy, bet settings or resets the session stats).
    /// </summary>
    public sealed class BettingContext
    {
        public BettingContext(IBetExecutor executor, BaseStrategy strategy, InternalBetSettings betSettings, SessionStats stats, Games game)
        {
            Executor = executor ?? throw new ArgumentNullException(nameof(executor));
            Strategy = strategy ?? throw new ArgumentNullException(nameof(strategy));
            BetSettings = betSettings ?? throw new ArgumentNullException(nameof(betSettings));
            Stats = stats ?? throw new ArgumentNullException(nameof(stats));
            CurrentGame = game;
        }

        public IBetExecutor Executor { get; set; }
        public BaseStrategy Strategy { get; set; }
        public InternalBetSettings BetSettings { get; set; }
        public SessionStats Stats { get; set; }
        public Games CurrentGame { get; set; }

        /// <summary>When false, stop conditions, stop triggers and strategy stop requests are ignored.</summary>
        public bool ApplyStopConditions { get; set; } = true;

        /// <summary>When false, stopping after a run time is ignored. Turn off when bets take no real time.</summary>
        public bool ApplyRunTimeLimit { get; set; } = true;

        /// <summary>When false, reset conditions and reset triggers are ignored.</summary>
        public bool ApplyResetConditions { get; set; } = true;

        /// <summary>Stop as soon as a bet wins.</summary>
        public bool StopOnWin { get; set; }

        /// <summary>Stop as soon as a bet loses.</summary>
        public bool StopOnLoss { get; set; }

        /// <summary>
        /// Track time-based stats (betting speed, profit per hour). Turn off when bets take no real
        /// time, where the speed calculation is meaningless.
        /// </summary>
        public bool TrackBettingSpeed { get; set; } = true;

        /// <summary>
        /// Track what the other side of each bet would have done. Turn off when results are made up
        /// to fit a win or loss, which says nothing about the other side.
        /// </summary>
        public bool TrackOppositeSide { get; set; } = true;

        /// <summary>
        /// Counts a finished bet into the session stats. Defaults to <see cref="SessionStats.UpdateStats"/>;
        /// the live bot replaces it to guard against counting a bet twice.
        /// </summary>
        public Action<Bet, bool>? CountBet { get; set; }

        /// <summary>Notification triggers (alarm, popup, email...), checked after every bet.</summary>
        public IReadOnlyList<Trigger>? NotificationTriggers { get; set; }

        /// <summary>Called for every notification trigger that fires.</summary>
        public Func<Trigger, Task>? OnNotification { get; set; }
    }
}
