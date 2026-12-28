using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Handlers;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.RangeDice;
using Gambler.Bot.Common.Games.Twist;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using System.Threading.Tasks;

namespace Gambler.Bot.Engine
{
    /// <summary>
    /// The single place that decides what happens after a bet. Live betting, the simulator and
    /// the streak table all use it, so they cannot drift apart.
    /// </summary>
    /// <remarks>
    /// <see cref="ProcessAsync"/> runs these steps in order; each is also usable on its own:
    /// <list type="number">
    /// <item><see cref="CheckPreStatsConditions"/>: reset/stop conditions on the stats before this bet is counted</item>
    /// <item><see cref="CountBet"/>: count the bet, refresh programmer mode's view of the stats</item>
    /// <item><see cref="RunNotificationTriggersAsync"/>, then <see cref="RunBetTriggersAsync"/></item>
    /// <item><see cref="CheckPostStatsConditions"/>: reset/stop conditions on the updated stats</item>
    /// <item><see cref="RunAutomaticActionsAsync"/>: automatic withdraw, bank, tip and seed reset</item>
    /// <item><see cref="CheckFinalStop"/>: stop on win, stop on loss, site busy</item>
    /// <item><see cref="ChooseNextBet"/>: a reset bet or the strategy's next bet</item>
    /// <item><see cref="ApplyHighLowSwitch"/>, then <see cref="ApplyBetLimits"/></item>
    /// </list>
    /// Actions in steps 3 and 5 still run when a stop condition has been met earlier in the same bet.
    /// </remarks>
    public static class BettingPipeline
    {
        public const string StrategyReturnedNoBet = "Strategy failed to generate next bet.";
        public const string SiteBusy = "A site action or error is still in progress.";
        public const string StopOnWinReason = "Stop On Win enabled - Bet won";
        public const string StopOnLossReason = "Stop On Loss enabled - Bet lost";
        public const string DefaultStopReason = "Stop condition met";

        /// <summary>The first bet of a session: the strategy's starting bet, with bet limits applied.</summary>
        public static PlaceBet? PrepareFirstBet(BettingContext context)
        {
            SyncProgrammerMode(context);
            PlaceBet? first = context.Strategy.Start(context.CurrentGame);
            if (first != null)
                ApplyBetLimits(first, context.BetSettings);
            return first;
        }

        public static async ValueTask<BetDecision> ProcessAsync(BettingContext context, Bet bet)
        {
            var decision = new BetDecision();
            var state = new BetProcessingState();

            CheckPreStatsConditions(context, bet, state);
            CountBet(context, bet);
            SyncProgrammerMode(context);
            await RunNotificationTriggersAsync(context);
            await RunBetTriggersAsync(context, decision, state);
            CheckPostStatsConditions(context, bet, state);
            await RunAutomaticActionsAsync(context, bet, decision);
            CheckFinalStop(context, bet, state);

            if (state.StopReason != null)
            {
                decision.StopReason = state.StopReason;
                return decision;
            }

            // site actions above may have changed the balance; let programmer mode see it
            if (decision.Actions.Count > 0)
                SyncProgrammerMode(context);

            PlaceBet? next = ChooseNextBet(context, bet, state.Reset, decision);
            if (next == null)
            {
                decision.StopReason = StrategyReturnedNoBet;
                decision.StopIsError = true;
                return decision;
            }
            ApplyHighLowSwitch(context, bet, next, state.SwitchSide);
            ApplyBetLimits(next, context.BetSettings);
            decision.NextBet = next;
            return decision;
        }

        /// <summary>Reset and stop conditions that look at the stats before the bet is counted.</summary>
        public static void CheckPreStatsConditions(BettingContext context, Bet bet, BetProcessingState state)
        {
            var settings = context.BetSettings;
            SiteStats siteStats = context.Executor.SiteStats;
            if (context.ApplyResetConditions && settings.CheckResetPreStats(bet, bet.IsWin, context.Stats, siteStats))
                state.Reset = true;
            if (context.ApplyStopConditions && settings.CheckStopPreStats(bet, bet.IsWin, context.Stats, out string response, siteStats))
                state.Stop(StopText(response));
        }

        /// <summary>Counts the bet into the session stats (through <see cref="BettingContext.CountBet"/> if set).</summary>
        public static void CountBet(BettingContext context, Bet bet)
        {
            if (context.CountBet != null)
                context.CountBet(bet, bet.IsWin);
            else
                context.Stats.UpdateStats(bet, bet.IsWin, context.TrackBettingSpeed,
                    context.TrackOppositeSide ? OppositeWins(bet, context.Executor.SiteDetails) : null,
                    ChanceToWin(bet, context.Executor.SiteDetails));
        }

        /// <summary>The bet's chance to win in percent, or null if the game or site cannot tell.</summary>
        public static decimal? ChanceToWin(Bet bet, SiteDetails? site)
        {
            IGameConfig? config = null;
            site?.GameSettings?.TryGetValue(bet.Game.ToString(), out config);
            return GameHandlers.TryGet(bet.Game)?.ChanceToWin(bet, config);
        }

        /// <summary>Whether the other side of the bet would have won, or null if the game or site cannot tell.</summary>
        public static bool? OppositeWins(Bet bet, SiteDetails? site)
        {
            IGameConfig? config = null;
            site?.GameSettings?.TryGetValue(bet.Game.ToString(), out config);
            return GameHandlers.TryGet(bet.Game)?.OppositeWins(bet, config);
        }

        /// <summary>Raises <see cref="BettingContext.OnNotification"/> for every enabled notification trigger that fires.</summary>
        public static async ValueTask RunNotificationTriggersAsync(BettingContext context)
        {
            if (context.NotificationTriggers == null || context.OnNotification == null)
                return;
            foreach (Trigger trigger in context.NotificationTriggers)
            {
                if (trigger.Enabled && trigger.CheckNotification(context.Stats, context.Executor.SiteStats))
                    await context.OnNotification(trigger);
            }
        }

        /// <summary>Runs the bet settings' triggers that fire: site actions, reset, switch side and stop.</summary>
        public static async ValueTask RunBetTriggersAsync(BettingContext context, BetDecision decision, BetProcessingState state)
        {
            IBetExecutor executor = context.Executor;
            SessionStats stats = context.Stats;
            foreach (Trigger trigger in context.BetSettings.Triggers)
            {
                if (!trigger.Enabled || !trigger.CheckNotification(stats, executor.SiteStats))
                    continue;
                switch (trigger.Action)
                {
                    case TriggerAction.Bank:
                        await BankAsync(decision, executor, trigger.GetValue(stats, executor.SiteStats));
                        break;
                    case TriggerAction.Invest:
                        await InvestAsync(decision, executor, trigger.GetValue(stats, executor.SiteStats));
                        break;
                    case TriggerAction.Tip:
                        await TipAsync(decision, executor, trigger.Destination, trigger.GetValue(stats, executor.SiteStats));
                        break;
                    case TriggerAction.Withdraw:
                        await WithdrawAsync(decision, executor, trigger.Destination, trigger.GetValue(stats, executor.SiteStats));
                        break;
                    case TriggerAction.ResetSeed:
                        await ResetSeedAsync(decision, executor);
                        break;
                    case TriggerAction.Reset:
                        if (context.ApplyResetConditions)
                            state.Reset = true;
                        break;
                    case TriggerAction.Switch:
                        state.SwitchSide = true;
                        break;
                    case TriggerAction.Stop:
                        if (context.ApplyStopConditions)
                            state.Stop($"Stop trigger fired: {trigger}");
                        break;
                }
            }
        }

        /// <summary>Reset and stop conditions that look at the stats after the bet is counted.</summary>
        public static void CheckPostStatsConditions(BettingContext context, Bet bet, BetProcessingState state)
        {
            var settings = context.BetSettings;
            SiteStats siteStats = context.Executor.SiteStats;
            if (context.ApplyResetConditions && settings.CheckResetPostStats(bet, bet.IsWin, context.Stats, siteStats))
                state.Reset = true;
            if (context.ApplyStopConditions && settings.CheckStopPOstStats(bet, bet.IsWin, context.Stats, out string response, siteStats, applyRunTime: context.ApplyRunTimeLimit))
                state.Stop(StopText(response));
        }

        /// <summary>The bet settings' automatic withdraw, bank, tip and seed reset.</summary>
        public static async ValueTask RunAutomaticActionsAsync(BettingContext context, Bet bet, BetDecision decision)
        {
            var settings = context.BetSettings;
            IBetExecutor executor = context.Executor;
            bool win = bet.IsWin;
            if (settings.CheckWithdraw(bet, win, context.Stats, out decimal withdrawAmount, executor.SiteStats, out string address))
                await WithdrawAsync(decision, executor, address, withdrawAmount);
            if (settings.CheckBank(bet, win, context.Stats, out decimal bankAmount, executor.SiteStats))
                await BankAsync(decision, executor, bankAmount);
            if (settings.CheckTips(bet, win, context.Stats, out decimal tipAmount, executor.SiteStats, out string receiver))
                await TipAsync(decision, executor, receiver, tipAmount);
            if (settings.CheckResetSeed(bet, win, context.Stats, executor.SiteStats))
                await ResetSeedAsync(decision, executor);
        }

        /// <summary>Stops that do not come from conditions: stop on win or loss, and the site still being busy.</summary>
        public static void CheckFinalStop(BettingContext context, Bet bet, BetProcessingState state)
        {
            if (context.StopOnWin && bet.IsWin)
                state.Stop(StopOnWinReason);
            if (context.StopOnLoss && !bet.IsWin)
                state.Stop(StopOnLossReason);
            if (context.Executor.IsBusy)
                state.Stop(SiteBusy);
        }

        /// <summary>The strategy's reset bet if a reset was asked for, otherwise its next bet.</summary>
        public static PlaceBet? ChooseNextBet(BettingContext context, Bet bet, bool reset, BetDecision decision)
        {
            if (!reset)
                return context.Strategy.CalculateNextBet(bet, bet.IsWin);
            decision.WasReset = true;
            decision.Actions.Add(new BetAction(BetActionType.Reset));
            return context.Strategy.RunReset(context.CurrentGame);
        }

        /// <summary>
        /// Applies the "switch high/low" bet setting, or a switch a trigger asked for, to the next bet,
        /// and tells the strategy so its own direction stays in step. Both together switch once.
        /// Returns true if the side was switched.
        /// </summary>
        public static bool ApplyHighLowSwitch(BettingContext context, Bet bet, PlaceBet next, bool switchRequested = false)
        {
            if (!context.BetSettings.CheckHighLow(bet, bet.IsWin, context.Stats, out bool newHigh, context.Executor.SiteStats))
            {
                // games without a high/low direction have nothing to switch
                if (!switchRequested || GameHandlers.TryGet(bet.Game)?.GetHigh(bet) is not bool high)
                    return false;
                newHigh = !high;
            }
            context.Strategy.SetHigh(newHigh);
            SetDirection(next, newHigh);
            return true;
        }

        /// <summary>
        /// Sets the bet's direction: high/low for dice and twist; for range dice, "high" flips
        /// between inside and outside the range.
        /// </summary>
        public static void SetDirection(PlaceBet bet, bool high)
            => GameHandlers.TryGet(bet.Game)?.SetDirection(bet, high);

        /// <summary>Clamps the bet amount to the enabled min/max bet settings.</summary>
        public static void ApplyBetLimits(PlaceBet bet, InternalBetSettings settings)
        {
            if (settings.EnableMaxBet && bet.Amount > settings.MaxBet)
                bet.Amount = settings.MaxBet;
            if (settings.EnableMinBet && bet.Amount < settings.MinBet)
                bet.Amount = settings.MinBet;
        }

        /// <summary>Gives programmer mode scripts copies of the current stats and site details.</summary>
        public static void SyncProgrammerMode(BettingContext context)
        {
            if (context.Strategy is not IProgrammerMode prog)
                return;
            prog.UpdateSessionStats(CopyHelper.CreateCopy<SessionStats>(context.Stats));
            if (context.Executor.SiteStats != null)
                prog.UpdateSiteStats(CopyHelper.CreateCopy<SiteStats>(context.Executor.SiteStats));
            prog.UpdateSite(context.Executor.SiteDetails, context.Executor.Currency);
        }

        internal static string StopText(string? response) => string.IsNullOrWhiteSpace(response) ? DefaultStopReason : response;

        static async ValueTask WithdrawAsync(BetDecision decision, IBetExecutor executor, string address, decimal amount)
            => decision.Actions.Add(new BetAction(BetActionType.Withdraw, amount, address, await executor.WithdrawAsync(address, amount)));

        static async ValueTask BankAsync(BetDecision decision, IBetExecutor executor, decimal amount)
            => decision.Actions.Add(new BetAction(BetActionType.Bank, amount, null, await executor.BankAsync(amount)));

        static async ValueTask InvestAsync(BetDecision decision, IBetExecutor executor, decimal amount)
            => decision.Actions.Add(new BetAction(BetActionType.Invest, amount, null, await executor.InvestAsync(amount)));

        static async ValueTask TipAsync(BetDecision decision, IBetExecutor executor, string receiver, decimal amount)
            => decision.Actions.Add(new BetAction(BetActionType.Tip, amount, receiver, await executor.TipAsync(receiver, amount)));

        static async ValueTask ResetSeedAsync(BetDecision decision, IBetExecutor executor)
            => decision.Actions.Add(new BetAction(BetActionType.ResetSeed, 0, null, await executor.ResetSeedAsync()));
    }

    /// <summary>What the steps of <see cref="BettingPipeline.ProcessAsync"/> have decided so far for one bet.</summary>
    public sealed class BetProcessingState
    {
        /// <summary>True when the strategy must be reset for the next bet.</summary>
        public bool Reset { get; set; }

        /// <summary>True when a trigger asked to switch between high and low for the next bet.</summary>
        public bool SwitchSide { get; set; }

        /// <summary>The first stop reason found, or null.</summary>
        public string? StopReason { get; private set; }

        /// <summary>Records a stop; the first reason wins.</summary>
        public void Stop(string reason) => StopReason ??= reason;
    }
}
