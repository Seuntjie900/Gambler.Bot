using System;
using System.Collections.Generic;

namespace Gambler.Bot.Strategies.Strategies.ChainReactionModels
{
    /// <summary>The ready-made rule lists.</summary>
    public enum ReactionSample
    {
        MartingaleWithLossCap,
        Paroli,
        DAlembert,
        TargetAndRestart,
    }

    /// <summary>Rule lists to start from. No list removes the house edge.</summary>
    public static class ReactionSamples
    {
        /// <summary>A new copy of the sample, with amounts to suit the starting bet.</summary>
        public static List<ReactionRule> Create(ReactionSample sample, decimal startAmount)
        {
            decimal unit = startAmount > 0 ? startAmount : 0.00000100m;
            ReactionRule stopAtLoss = Rule(ReactionSubject.Loss, ReactionCondition.GreaterThanOrEqualTo, 200 * unit, ReactionAction.Stop);
            switch (sample)
            {
                case ReactionSample.MartingaleWithLossCap:
                    return new List<ReactionRule>
                    {
                        stopAtLoss,
                        // takes the loss of a long streak instead of doubling on
                        Last(Rule(ReactionSubject.Losses, ReactionCondition.EveryStreakOf, 7, ReactionAction.ResetBet)),
                        Rule(ReactionSubject.Losses, ReactionCondition.Every, 1, ReactionAction.IncreaseBetPercent, 100),
                        Rule(ReactionSubject.Wins, ReactionCondition.Every, 1, ReactionAction.ResetBet),
                    };
                case ReactionSample.Paroli:
                    return new List<ReactionRule>
                    {
                        // three wins in a row complete a round
                        Last(Rule(ReactionSubject.Wins, ReactionCondition.EveryStreakOf, 3, ReactionAction.ResetBet)),
                        Rule(ReactionSubject.Wins, ReactionCondition.Every, 1, ReactionAction.IncreaseBetPercent, 100),
                        Rule(ReactionSubject.Losses, ReactionCondition.Every, 1, ReactionAction.ResetBet),
                    };
                case ReactionSample.DAlembert:
                    return new List<ReactionRule>
                    {
                        Rule(ReactionSubject.Losses, ReactionCondition.Every, 1, ReactionAction.AddToBet, unit),
                        Rule(ReactionSubject.Wins, ReactionCondition.Every, 1, ReactionAction.SubtractFromBet, unit),
                        Rule(ReactionSubject.BetAmount, ReactionCondition.LowerThan, unit, ReactionAction.ResetBet),
                    };
                case ReactionSample.TargetAndRestart:
                    const string round = "round";
                    var target = new ReactionRule
                    {
                        Conditions = { [0] = new ReactionCheck(ReactionSubject.Variable, ReactionCondition.GreaterThanOrEqualTo, 10 * unit) { Variable = round } },
                        Actions = { [0] = new ReactionStep(ReactionAction.ResetBet) },
                    };
                    target.Actions.Add(new ReactionStep(ReactionAction.SetVariable, 0) { Variable = round });
                    var count = Rule(ReactionSubject.Bets, ReactionCondition.Every, 1, ReactionAction.AddProfitToVariable);
                    count.Actions[0].Variable = round;
                    return new List<ReactionRule>
                    {
                        stopAtLoss,
                        count,
                        Last(target),
                        Rule(ReactionSubject.Losses, ReactionCondition.EveryStreakOf, 2, ReactionAction.IncreaseBetPercent, 50),
                    };
                default:
                    throw new ArgumentOutOfRangeException(nameof(sample));
            }
        }

        static ReactionRule Rule(ReactionSubject subject, ReactionCondition condition, decimal threshold, ReactionAction action, decimal value = 0)
            => new ReactionRule(new ReactionCheck(subject, condition, threshold), new ReactionStep(action, value));

        static ReactionRule Last(ReactionRule rule)
        {
            rule.SkipRest = true;
            return rule;
        }
    }
}
