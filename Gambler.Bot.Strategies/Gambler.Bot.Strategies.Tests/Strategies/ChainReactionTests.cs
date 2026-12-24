using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.ChainReactionModels;
using System.Text.Json;
using static Gambler.Bot.Strategies.Strategies.ChainReactionModels.ReactionAction;
using static Gambler.Bot.Strategies.Strategies.ChainReactionModels.ReactionCondition;
using static Gambler.Bot.Strategies.Strategies.ChainReactionModels.ReactionSubject;

namespace Gambler.Bot.Strategies.Tests.Strategies
{
    public class ChainReactionTests
    {
        SessionStats _stats = new();
        readonly List<string> _stops = new();
        decimal _balance = 1000m;
        DiceBet? _last;

        ChainReaction Create(params ReactionRule[] rules)
        {
            var strategy = new ChainReaction
            {
                StartAmount = 1m,
                StartChance = 50m,
                StartHigh = true,
                Rules = rules.ToList(),
                Config = new DiceConfig { Edge = 1m, MaxRoll = 99.99m },
            };
            strategy.OnNeedStats += (_, _) => _stats;
            strategy.NeedBalance += () => _balance;
            strategy.Stop += (_, e) => _stops.Add(e.Reason);
            return strategy;
        }

        static ReactionRule Rule(ReactionSubject subject, ReactionCondition condition, decimal threshold, ReactionAction action, decimal value = 0)
            => new() { Subject = subject, Condition = condition, Threshold = threshold, Action = action, Value = value };

        /// <summary>Plays the bet the way the bot does: count it, then ask for the next one.</summary>
        PlaceDiceBet Play(ChainReaction strategy, PlaceDiceBet bet, bool win)
        {
            _last = new DiceBet { TotalAmount = bet.Amount, Chance = bet.Chance, High = bet.High, IsWin = win, Profit = win ? bet.Amount : -bet.Amount };
            _stats.UpdateStats(_last, win, false);
            return (PlaceDiceBet)strategy.CalculateNextBet(_last, win);
        }

        /// <summary>The amounts bet over a run of wins (W) and losses (L), the first bet included.</summary>
        decimal[] Amounts(ChainReaction strategy, string results)
        {
            var bet = (PlaceDiceBet)strategy.Start(Games.Dice);
            var amounts = new List<decimal> { bet.Amount };
            foreach (char result in results)
            {
                bet = Play(strategy, bet, result == 'W');
                amounts.Add(bet.Amount);
            }
            return amounts.ToArray();
        }

        [Fact]
        public void TheDefaultRules_DoubleOnLoss_AndResetOnWin()
        {
            var strategy = Create(new ChainReaction().Rules.ToArray());

            Assert.Equal(new[] { 1m, 2m, 4m, 1m, 1m, 2m }, Amounts(strategy, "LLWWL"));
        }

        // each match adds 1 to the bet, so the amounts show which bets the rule reacted to
        [Theory]
        [DecimalData(Losses, Every, 2, "LWLLWL", new[] { 1, 1, 1, 2, 2, 2, 3 })]
        [DecimalData(Wins, Every, 2, "WLWWLW", new[] { 1, 1, 1, 2, 2, 2, 3 })]
        [DecimalData(Bets, Every, 3, "LWLWLW", new[] { 1, 1, 1, 2, 2, 2, 3 })]
        [DecimalData(Losses, EveryStreakOf, 2, "LWLLLL", new[] { 1, 1, 1, 1, 2, 2, 3 })]
        [DecimalData(Losses, FirstStreakOf, 2, "LLLLWLL", new[] { 1, 1, 2, 2, 2, 2, 2, 3 })]
        [DecimalData(Losses, StreakGreaterThan, 2, "LLLLW", new[] { 1, 1, 1, 2, 3, 3 })]
        [DecimalData(Wins, StreakLowerThan, 2, "WWLW", new[] { 1, 2, 2, 2, 3 })]
        [DecimalData(Losses, Every, 0, "LL", new[] { 1, 1, 1 })]
        public void CountConditions_ReactToTheRightBets(ReactionSubject subject, ReactionCondition condition, int threshold, string results, int[] expected)
        {
            var strategy = Create(Rule(subject, condition, threshold, AddToBet, 1));

            Assert.Equal(expected.Select(x => (decimal)x), Amounts(strategy, results));
        }

        [Theory]
        [DecimalData(Profit, GreaterThan, 1, "WW", 1)]
        [DecimalData(Profit, GreaterThanOrEqualTo, 2, "WW", 1)]
        [DecimalData(Profit, LowerThan, -1, "LL", 1)]
        [DecimalData(Loss, GreaterThanOrEqualTo, 2, "LL", 1)]
        [DecimalData(Loss, GreaterThanOrEqualTo, 2, "WW", 0)]
        [DecimalData(Balance, LowerThanOrEqualTo, 1000, "L", 1)]
        [DecimalData(Balance, GreaterThan, 1000, "W", 0)]
        public void AmountConditions_CanStop(ReactionSubject subject, ReactionCondition condition, int threshold, string results, int stops)
        {
            Amounts(Create(Rule(subject, condition, threshold, Stop)), results);

            Assert.Equal(stops, _stops.Count);
        }

        [Theory]
        [DecimalData(IncreaseBetPercent, 50, 1.5, 50, true)]
        [DecimalData(DecreaseBetPercent, 50, 0.5, 50, true)]
        [DecimalData(AddToBet, 2, 3, 50, true)]
        [DecimalData(SubtractFromBet, 5, 0, 50, true)]
        [DecimalData(SetBet, 7, 7, 50, true)]
        [DecimalData(IncreaseChancePercent, 10, 1, 55, true)]
        [DecimalData(IncreaseChancePercent, 500, 1, 98.99, true)]
        [DecimalData(DecreaseChancePercent, 10, 1, 45, true)]
        [DecimalData(AddToChance, 5, 1, 55, true)]
        [DecimalData(SubtractFromChance, 60, 1, 0.0001, true)]
        [DecimalData(SetChance, 20, 1, 20, true)]
        [DecimalData(SwitchHighLow, 0, 1, 50, false)]
        public void Actions_ChangeTheNextBet(ReactionAction action, decimal value, decimal amount, decimal chance, bool high)
        {
            var strategy = Create(Rule(Losses, Every, 1, action, value));

            var next = Play(strategy, (PlaceDiceBet)strategy.Start(Games.Dice), false);

            Assert.Equal((amount, chance, high), (next.Amount, next.Chance, next.High));
        }

        [Fact]
        public void Rules_ApplyInOrder_AndDisabledOnesAreSkipped()
        {
            var add = Rule(Losses, Every, 1, AddToBet, 1);
            var twice = Rule(Losses, Every, 1, IncreaseBetPercent, 100);
            var off = Rule(Losses, Every, 1, SetBet, 50);
            off.Enabled = false;

            Assert.Equal(4m, Amounts(Create(add, twice, off), "L")[1]);
            Assert.Equal(3m, Amounts(Create(twice, add, off), "L")[1]);
        }

        [Fact]
        public void ChanceAndDirection_StayUntilReset()
        {
            var strategy = Create(
                Rule(Losses, Every, 1, SetChance, 20),
                Rule(Losses, Every, 1, SwitchHighLow),
                Rule(Wins, FirstStreakOf, 2, ResetChance));
            var bet = Play(strategy, (PlaceDiceBet)strategy.Start(Games.Dice), false);
            bet = Play(strategy, bet, true);
            Assert.Equal((20m, false), (bet.Chance, bet.High));

            bet = Play(strategy, bet, true);
            Assert.Equal((50m, false), (bet.Chance, bet.High));

            Assert.True(((PlaceDiceBet)strategy.RunReset(Games.Dice)).High);
        }

        [Fact]
        public void EarlierRuns_DoNotCount()
        {
            _stats = new SessionStats { Bets = 11, Wins = 4, Losses = 7, LossStreak = 3, Profit = 500 };
            var strategy = Create(
                Rule(Losses, FirstStreakOf, 2, AddToBet, 1),
                Rule(Bets, Every, 3, AddToBet, 10),
                Rule(Profit, GreaterThanOrEqualTo, 5, Stop));

            Assert.Equal(new[] { 1m, 1m, 2m, 12m }, Amounts(strategy, "LLL"));
            Assert.Empty(_stops);
        }

        [Fact]
        public void AReset_KeepsCounting()
        {
            var strategy = Create(Rule(Loss, GreaterThanOrEqualTo, 2, Stop));
            var bet = Play(strategy, (PlaceDiceBet)strategy.Start(Games.Dice), false);

            bet = (PlaceDiceBet)strategy.RunReset(Games.Dice);
            Play(strategy, bet, false);

            Assert.Single(_stops);
        }

        [Fact]
        public void ClearingTheStatsWhileBetting_StartsTheCountsAgain()
        {
            _stats = new SessionStats { Bets = 10, Losses = 10, Profit = -10 };
            var strategy = Create(Rule(Losses, Every, 2, AddToBet, 1));
            var bet = Play(strategy, (PlaceDiceBet)strategy.Start(Games.Dice), false);

            _stats = new SessionStats();
            bet = Play(strategy, bet, false);
            Assert.Equal(1m, bet.Amount);
            Assert.Equal(2m, Play(strategy, bet, false).Amount);
        }

        [Fact]
        public void ClearingTheStats_IsNoticed_WhenTheRunBeganWithOneBet()
        {
            _stats = new SessionStats { Bets = 1, Losses = 1, LossStreak = 1, Profit = -1 };
            var strategy = Create(Rule(Losses, Every, 1, IncreaseBetPercent, 100));
            var bet = (PlaceDiceBet)strategy.Start(Games.Dice);

            _stats = new SessionStats();
            Assert.Equal(2m, Play(strategy, bet, false).Amount);
        }

        [Fact]
        public void AFailedFirstBet_TreatedAsLost_DoesNotCountTheEarlierRun()
        {
            _stats = new SessionStats { Bets = 10, Losses = 10, LossStreak = 10, Profit = -10 };
            var strategy = Create(Rule(Loss, GreaterThanOrEqualTo, 5, Stop));
            strategy.Start(Games.Dice);

            strategy.CalculateNextBet(new DiceBet { TotalAmount = 1, Chance = 50, High = true }, false);

            Assert.Empty(_stops);
        }

        [Fact]
        public void ResumingAfterAStop_GivesTheSameNextBet_WithoutStoppingAgain()
        {
            var strategy = Create(Rule(Losses, Every, 1, IncreaseChancePercent, 10), Rule(Losses, FirstStreakOf, 1, Stop));
            var next = Play(strategy, (PlaceDiceBet)strategy.Start(Games.Dice), false);

            var resumed = (PlaceDiceBet)strategy.CalculateNextBet(_last, false);

            Assert.Equal((next.Amount, next.Chance), (resumed.Amount, resumed.Chance));
            Assert.Single(_stops);
        }

        [Fact]
        public void TreatingALostBetAsWon_UndoesWhatTheLossDid()
        {
            var strategy = Create(Rule(Losses, Every, 1, AddToChance, 10));
            Play(strategy, (PlaceDiceBet)strategy.Start(Games.Dice), false);

            Assert.Equal(50m, ((PlaceDiceBet)strategy.CalculateNextBet(_last, true)).Chance);
        }

        [Fact]
        public void TheRulesAreSavedWithTheStrategy()
        {
            var strategy = Create(Rule(Balance, LowerThan, 12.5m, SetBet, 3));

            var copy = JsonSerializer.Deserialize<ChainReaction>(JsonSerializer.Serialize(strategy))!;

            Assert.Equal((1m, 50m, true), (copy.StartAmount, copy.StartChance, copy.StartHigh));
            Assert.Equal(strategy.Rules[0].ToString(), Assert.Single(copy.Rules).ToString());
        }

        [Fact]
        public void AClonedRule_HasTheSameValues_AndDoesNotFollowTheOriginal()
        {
            var rule = Rule(Balance, LowerThan, 12.5m, SetBet, 3);
            rule.Enabled = false;

            var clone = rule.Clone();
            Assert.Equivalent(rule, clone, strict: true);

            rule.Subject = Losses;
            rule.Value = 4;
            Assert.Equal((Balance, 3m), (clone.Subject, clone.Value));
        }

        [Fact]
        public void EveryConditionFitsEitherCountsOrAmounts()
        {
            foreach (ReactionCondition condition in Enum.GetValues<ReactionCondition>())
                Assert.NotEqual(ReactionRule.Fits(condition, Bets), ReactionRule.Fits(condition, Profit));
        }
    }
}
