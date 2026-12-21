using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.Twist;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Engine.Executors;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using System;
using System.Collections.Generic;


namespace Gambler.Bot.Engine
{
    public class StreakResult
    {
        public int BetNumber { get; set; }
        public bool Placed { get; set; }
        public decimal Amount { get; set; }
        public decimal? Chance { get; set; }
        public decimal? Payout { get; set; }
        public bool? High { get; set; }
        public decimal Profit { get; set; }
        public decimal CumulativeProfit { get; set; }
        public decimal Balance { get; set; }
        public string? Note { get; set; }
    }

    /// <summary>
    /// Runs a strategy through a fixed sequence of wins and losses (the streak table), using the
    /// same <see cref="BettingPipeline"/> as live betting and the simulator.
    /// </summary>
    public static class StreakRunner
    {
        public static List<StreakResult> Run(bool[] outcomes, SiteDetails site, BaseStrategy sourceStrategy,
            InternalBetSettings sourceBetSettings, Games game, decimal startingBalance,
            bool applyStopConditions = true, bool applyResetConditions = true)
        {
            // a bet limit of 0 means "no limit" to the session, so an empty streak must stop here
            if (outcomes.Length == 0)
                return new List<StreakResult>();
            var strategy = StrategyCopies.Copy(sourceStrategy);
            var betSettings = StrategyCopies.Copy(sourceBetSettings);
            if (strategy is IProgrammerMode prog)
            {
                prog.SetSimulation(true);
                prog.LoadScript();
            }

            var executor = new ScriptedOutcomeExecutor(outcomes, site, startingBalance);
            var context = new BettingContext(executor, strategy, betSettings, new SessionStats(true), game)
            {
                ApplyStopConditions = applyStopConditions,
                ApplyResetConditions = applyResetConditions,
                // bets here take no time, so betting speed is meaningless and its division can throw
                TrackBettingSpeed = false,
            };
            var session = new BettingSession(context);
            var results = new List<StreakResult>(outcomes.Length);
            decimal profit = 0;
            session.BetCompleted += (s, e) =>
            {
                profit += e.Bet.Profit;
                IGameConfig config = site.GameSettings[e.Bet.Game.ToString()];
                var result = new StreakResult
                {
                    BetNumber = (int)e.BetNumber,
                    Placed = true,
                    Amount = e.Bet.TotalAmount,
                    Profit = e.Bet.Profit,
                    CumulativeProfit = profit,
                    Balance = executor.Balance,
                };
                switch (e.Bet)
                {
                    case DiceBet d:
                        result.Chance = d.Chance;
                        result.High = d.High;
                        result.Payout = d.Chance > 0 ? (100m - ((DiceConfig)config).Edge) / d.Chance : null;
                        break;
                    case TwistBet t:
                        result.Chance = t.Chance;
                        result.High = t.High;
                        result.Payout = t.Chance > 0 ? (100m - ((TwistConfig)config).Edge) / t.Chance : null;
                        break;
                    case LimboBet l:
                        result.Payout = l.Payout;
                        result.Chance = l.Payout > 0 ? (100m - ((LimboConfig)config).Edge) / l.Payout : null;
                        break;
                }
                var notes = new List<string>();
                if (executor.Balance < 0)
                    notes.Add("Balance below 0");
                foreach (BetAction action in e.Decision.Actions)
                {
                    switch (action.Type)
                    {
                        case BetActionType.Withdraw: notes.Add($"Withdraw {action.Amount:0.########}"); break;
                        case BetActionType.Bank: notes.Add($"Bank {action.Amount:0.########}"); break;
                        case BetActionType.Tip: notes.Add($"Tip {action.Amount:0.########}"); break;
                        case BetActionType.Invest: notes.Add($"Invest {action.Amount:0.########}"); break;
                        case BetActionType.ResetSeed: notes.Add("Reset seed"); break;
                        case BetActionType.Reset: notes.Add("Reset"); break;
                    }
                }
                result.Note = string.Join(", ", notes);
                results.Add(result);
            };

            SessionResult end = session.RunAsync(outcomes.Length).GetAwaiter().GetResult();
            if (end.Reason == SessionEndReason.Error)
                throw new InvalidOperationException(end.Message);

            // outcomes after a stop were never bet on
            int firstUnplaced = results.Count;
            for (int i = firstUnplaced; i < outcomes.Length; i++)
                results.Add(new StreakResult { BetNumber = i + 1, Placed = false, Note = i == firstUnplaced ? end.Message : null });
            return results;
        }
    }
}
