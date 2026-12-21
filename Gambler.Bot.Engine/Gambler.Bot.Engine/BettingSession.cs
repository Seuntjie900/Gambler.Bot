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

    public enum SessionEndReason { BetLimitReached, Stopped, Cancelled, BetFailed, Error }

    public sealed record SessionResult(SessionEndReason Reason, string? Message, long BetsPlaced);

    /// <summary>
    /// Runs the place → decide → place loop: places a bet through the executor, lets
    /// <see cref="BettingPipeline"/> decide what happens next, and repeats until a stop, a
    /// failure, cancellation or the bet limit.
    /// </summary>
    /// <remarks>
    /// The session takes over the strategy's <see cref="BaseStrategy.NeedBalance"/>,
    /// <see cref="BaseStrategy.OnNeedStats"/> and <see cref="BaseStrategy.Stop"/> events while it
    /// runs, so give it a strategy that nothing else is driving (see <see cref="StrategyCopies"/>).
    /// </remarks>
    public sealed class BettingSession
    {
        public BettingSession(BettingContext context)
        {
            Context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public BettingContext Context { get; }
        public long BetsPlaced { get; private set; }

        /// <summary>Raised after every bet has been processed, on the session's thread.</summary>
        public event EventHandler<BetCompletedEventArgs>? BetCompleted;

        /// <param name="maxBets">Stop after this many bets; 0 or less for no limit.</param>
        /// <exception cref="InvalidOperationException">The strategy gave no first bet.</exception>
        public async Task<SessionResult> RunAsync(long maxBets = 0, CancellationToken cancellationToken = default)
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
            strategy.NeedBalance += needBalance;
            strategy.OnNeedStats += needStats;
            strategy.Stop += stop;
            try
            {
                PlaceBet? next = BettingPipeline.PrepareFirstBet(Context);
                if (next == null)
                    throw new InvalidOperationException("The strategy returned no bet (Reset/NextBet failed or returned null). Check the strategy and any script errors.");
                if (strategyStop != null)
                    return End(SessionEndReason.Stopped, strategyStop);

                while (true)
                {
                    if (cancellationToken.IsCancellationRequested)
                        return End(SessionEndReason.Cancelled, "Stopped");
                    if (maxBets > 0 && BetsPlaced >= maxBets)
                        return End(SessionEndReason.BetLimitReached, null);

                    if (next.Game != Context.CurrentGame)
                    {
                        // the strategy switched game: give it that game's settings
                        Context.CurrentGame = next.Game;
                        if (Context.Executor.SiteDetails?.GameSettings?.TryGetValue(next.Game.ToString(), out IGameConfig? config) == true)
                            strategy.Config = config;
                    }
                    Bet? bet = await Context.Executor.PlaceBetAsync(next, cancellationToken);
                    if (bet == null)
                        return End(SessionEndReason.BetFailed, Context.Executor.LastFailureReason ?? "The bet could not be placed.");
                    BetsPlaced++;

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
                strategy.NeedBalance -= needBalance;
                strategy.OnNeedStats -= needStats;
                strategy.Stop -= stop;
            }
        }

        SessionResult End(SessionEndReason reason, string? message) => new SessionResult(reason, message, BetsPlaced);
    }
}
