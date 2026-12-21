using Gambler.Bot.Helpers;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Gambler.Bot.Engine
{
    public sealed class BetCompletedEventArgs : EventArgs
    {
        public BetCompletedEventArgs(Bet bet, BetDecision decision, long betNumber)
        {
            Bet = bet;
            Decision = decision;
            BetNumber = betNumber;
        }

        public Bet Bet { get; }
        public BetDecision Decision { get; }

        /// <summary>1 for the first bet of the session.</summary>
        public long BetNumber { get; }
    }

    public sealed class BetPlacedEventArgs : EventArgs
    {
        public BetPlacedEventArgs(Bet bet, long betNumber)
        {
            Bet = bet;
            BetNumber = betNumber;
        }

        public Bet Bet { get; }

        /// <summary>1 for the first bet of the session.</summary>
        public long BetNumber { get; }
    }

    public sealed class BetFailedEventArgs : EventArgs
    {
        public BetFailedEventArgs(PlaceBet bet, BetFailure failure, ErrorActions action, int retry)
        {
            Bet = bet;
            Failure = failure;
            Action = action;
            Retry = retry;
        }

        /// <summary>The bet that could not be placed.</summary>
        public PlaceBet Bet { get; }
        public BetFailure Failure { get; }

        /// <summary>What the session does about it.</summary>
        public ErrorActions Action { get; }

        /// <summary>How many times in a row a bet has now failed (1 for the first failure).</summary>
        public int Retry { get; }
    }

    public enum SessionEndReason { BetLimitReached, Stopped, Cancelled, BetFailed, Error }

    public sealed record SessionResult(SessionEndReason Reason, string? Message, long BetsPlaced, Bet? LastBet = null);

    /// <summary>How a <see cref="BettingSession"/> paces bets and handles failed ones.</summary>
    public sealed class BettingSessionOptions
    {
        /// <summary>
        /// Wait between bets for the site, the bet's and strategy's bet delay and the bot speed
        /// setting (see <see cref="BetTiming"/>). Off for offline sessions.
        /// </summary>
        public bool ApplyBetDelays { get; init; }

        /// <summary>
        /// What to do when a bet fails. Without one, a failed bet ends the session.
        /// </summary>
        public ErrorPolicy? ErrorPolicy { get; init; }

        public IBetClock Clock { get; init; } = SystemBetClock.Instance;
    }

    /// <summary>
    /// Runs the place → decide → place loop: places a bet through the executor, lets
    /// <see cref="BettingPipeline"/> decide what happens next, and repeats until a stop, a
    /// failure, cancellation or the bet limit.
    /// </summary>
    /// <remarks>
    /// The session takes over the strategy's <see cref="BaseStrategy.NeedBalance"/>,
    /// <see cref="BaseStrategy.OnNeedStats"/> and <see cref="BaseStrategy.Stop"/> events while it
    /// runs, so give it a strategy that nothing else is driving (see <see cref="StrategyCopies"/>).
    /// <see cref="RequestStop"/> and <see cref="RequestReset"/> may be called from any thread.
    /// A bet already sent to the site is always waited for, never sent twice.
    /// </remarks>
    public sealed class BettingSession
    {
        readonly BettingSessionOptions _options;
        readonly object _requestLock = new();
        CancellationTokenSource? _stopSource;
        string? _stopRequest;
        bool _resetRequest;

        public BettingSession(BettingContext context, BettingSessionOptions? options = null)
        {
            Context = context ?? throw new ArgumentNullException(nameof(context));
            _options = options ?? new BettingSessionOptions();
        }

        public BettingContext Context { get; }
        public long BetsPlaced { get; private set; }

        /// <summary>The last bet placed, or the bet the session resumed from.</summary>
        public Bet? LastBet { get; private set; }

        /// <summary>Raised as soon as a bet has been placed, before it is processed.</summary>
        public event EventHandler<BetPlacedEventArgs>? BetPlaced;

        /// <summary>Raised after every bet has been processed, on the session's thread.</summary>
        public event EventHandler<BetCompletedEventArgs>? BetCompleted;

        /// <summary>Raised when a bet could not be placed, with what the session will do about it.</summary>
        public event EventHandler<BetFailedEventArgs>? BetFailed;

        /// <summary>
        /// Stops the session once the bet in flight (if any) has been processed. A wait for the next
        /// bet ends at once. The first reason given is the one reported.
        /// </summary>
        public void RequestStop(string reason)
        {
            CancellationTokenSource? source;
            lock (_requestLock)
            {
                _stopRequest ??= string.IsNullOrWhiteSpace(reason) ? "Stopped" : reason;
                source = _stopSource;
            }
            try { source?.Cancel(); }
            catch (ObjectDisposedException) { }
        }

        /// <summary>Makes the next bet the strategy's reset bet.</summary>
        public void RequestReset()
        {
            lock (_requestLock)
                _resetRequest = true;
        }

        /// <param name="maxBets">Stop after this many bets; 0 or less for no limit.</param>
        /// <param name="resumeFrom">
        /// Carry on from this bet (already processed in an earlier session) instead of starting
        /// the strategy afresh.
        /// </param>
        /// <exception cref="InvalidOperationException">The strategy gave no first bet.</exception>
        public async Task<SessionResult> RunAsync(long maxBets = 0, CancellationToken cancellationToken = default, Bet? resumeFrom = null)
        {
            BaseStrategy strategy = Context.Strategy;
            string? strategyStop = null;
            BaseStrategy.dNeedBalance needBalance = () => Context.Executor.SiteStats?.Balance ?? 0;
            BaseStrategy.dNeedStats needStats = (s, e) => Context.Stats;
            BaseStrategy.dStop stop = (s, e) =>
            {
                if (Context.ApplyStopConditions)
                    strategyStop = string.IsNullOrWhiteSpace(e.Reason) ? "Stopped by strategy" : e.Reason;
            };
            using var stopSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            lock (_requestLock)
                _stopSource = stopSource;
            if (_stopRequest != null)
                stopSource.Cancel();

            strategy.NeedBalance += needBalance;
            strategy.OnNeedStats += needStats;
            strategy.Stop += stop;
            try
            {
                LastBet = resumeFrom;
                PlaceBet? next = resumeFrom == null ? BettingPipeline.PrepareFirstBet(Context) : ResumeBet(resumeFrom);
                if (next == null)
                    throw new InvalidOperationException("The strategy returned no bet (Reset/NextBet failed or returned null). Check the strategy and any script errors.");
                if (strategyStop != null)
                    return End(SessionEndReason.Stopped, strategyStop);

                DateTime lastBetTime = _options.Clock.UtcNow;
                int failures = 0;
                while (true)
                {
                    if (StoppedOrCancelled(cancellationToken) is SessionResult ended)
                        return ended;
                    if (maxBets > 0 && BetsPlaced >= maxBets)
                        return End(SessionEndReason.BetLimitReached, null);
                    if (TakeResetRequest())
                        next = ResetBet() ?? next;

                    SwitchGameIfNeeded(next);
                    if (_options.ApplyBetDelays)
                    {
                        decimal delay = BetTiming.DelayBeforeNextBet(
                            Context.Executor.TimeToBet(next),
                            next.BetDelay,
                            Context.Strategy.GetBetDelay(),
                            Context.BetSettings.EnableBotSpeed ? Context.BetSettings.BotSpeed : 0,
                            (decimal)(_options.Clock.UtcNow - lastBetTime).TotalMilliseconds);
                        if (!await Wait(TimeSpan.FromMilliseconds((double)delay), stopSource.Token))
                            continue; // stopped while waiting: the top of the loop says how
                    }

                    Bet? bet = await Context.Executor.PlaceBetAsync(next, cancellationToken);
                    lastBetTime = _options.Clock.UtcNow;
                    if (bet == null)
                    {
                        BetFailure failure = Context.Executor.LastFailure ?? BetFailure.Unknown();
                        ErrorPolicy? policy = _options.ErrorPolicy;
                        if (policy == null)
                            return End(SessionEndReason.BetFailed, failure.Message);

                        ErrorActions action = policy.Resolve(Context.Strategy, failure);
                        BetFailed?.Invoke(this, new BetFailedEventArgs(next, failure, action, failures + 1));
                        if (action == ErrorActions.Stop)
                            return End(SessionEndReason.BetFailed, $"{failure.Type} error: {failure.Message} - set to stop.");
                        if (!policy.CanRetry(failures))
                            return End(SessionEndReason.BetFailed, $"{failure.Type} error: {failure.Message} - gave up after {failures} {(failures == 1 ? "retry" : "retries")}.");
                        failures++;
                        next = BetAfterFailure(action, next);
                        await Wait(policy.RetryDelay, stopSource.Token);
                        continue;
                    }

                    failures = 0;
                    BetsPlaced++;
                    LastBet = bet;
                    BetPlaced?.Invoke(this, new BetPlacedEventArgs(bet, BetsPlaced));

                    BetDecision decision = await BettingPipeline.ProcessAsync(Context, bet);
                    BetCompleted?.Invoke(this, new BetCompletedEventArgs(bet, decision, BetsPlaced));

                    if (decision.Stop)
                        return End(decision.StopIsError ? SessionEndReason.Error : SessionEndReason.Stopped, decision.StopReason);
                    if (strategyStop != null)
                        return End(SessionEndReason.Stopped, strategyStop);
                    next = decision.NextBet!;
                }
            }
            finally
            {
                lock (_requestLock)
                    _stopSource = null;
                strategy.NeedBalance -= needBalance;
                strategy.OnNeedStats -= needStats;
                strategy.Stop -= stop;
            }
        }

        SessionResult? StoppedOrCancelled(CancellationToken cancellationToken)
        {
            string? requested;
            lock (_requestLock)
                requested = _stopRequest;
            if (requested != null)
                return End(SessionEndReason.Stopped, requested);
            if (cancellationToken.IsCancellationRequested)
                return End(SessionEndReason.Cancelled, "Stopped");
            return null;
        }

        bool TakeResetRequest()
        {
            lock (_requestLock)
            {
                bool reset = _resetRequest;
                _resetRequest = false;
                return reset;
            }
        }

        /// <summary>The bet to place after a failed one, for the error action chosen.</summary>
        PlaceBet BetAfterFailure(ErrorActions action, PlaceBet failed)
        {
            switch (action)
            {
                case ErrorActions.Reset:
                    return ResetBet() ?? failed;
                case ErrorActions.ResumeAsWin:
                case ErrorActions.ResumeAsLoss:
                    // carry on as if the last bet that went through had won (or lost)
                    if (LastBet == null)
                        return ResetBet() ?? failed;
                    PlaceBet? next = Context.Strategy.CalculateNextBet(LastBet, action == ErrorActions.ResumeAsWin);
                    if (next == null)
                        return failed;
                    BettingPipeline.ApplyBetLimits(next, Context.BetSettings);
                    return next;
                default:
                    // Retry and Resume: place the same bet again
                    return failed;
            }
        }

        PlaceBet? ResetBet()
        {
            PlaceBet? reset = Context.Strategy.RunReset(Context.CurrentGame);
            if (reset != null)
                BettingPipeline.ApplyBetLimits(reset, Context.BetSettings);
            return reset;
        }

        PlaceBet? ResumeBet(Bet last)
        {
            BettingPipeline.SyncProgrammerMode(Context);
            PlaceBet? next = Context.Strategy.CalculateNextBet(last, last.IsWin);
            if (next != null)
                BettingPipeline.ApplyBetLimits(next, Context.BetSettings);
            return next;
        }

        void SwitchGameIfNeeded(PlaceBet next)
        {
            if (next.Game == Context.CurrentGame)
                return;
            // the strategy switched game: give it that game's settings
            Context.CurrentGame = next.Game;
            if (Context.Executor.SiteDetails?.GameSettings?.TryGetValue(next.Game.ToString(), out var config) == true)
                Context.Strategy.Config = config;
        }

        /// <summary>Waits; returns false if the wait was cut short by a stop or cancellation.</summary>
        async Task<bool> Wait(TimeSpan delay, CancellationToken token)
        {
            if (delay <= TimeSpan.Zero)
                return !token.IsCancellationRequested;
            try
            {
                await _options.Clock.Delay(delay, token);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        SessionResult End(SessionEndReason reason, string? message) => new(reason, message, BetsPlaced, LastBet);
    }
}
