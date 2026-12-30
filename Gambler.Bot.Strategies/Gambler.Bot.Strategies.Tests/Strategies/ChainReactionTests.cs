using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.HiLo;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.RangeDice;
using Gambler.Bot.Common.Games.Twist;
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
            => new(new ReactionCheck(subject, condition, threshold), new ReactionStep(action, value));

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

            rule.Conditions[0].Subject = Losses;
            rule.Actions[0].Value = 4;
            rule.Conditions.Add(new ReactionCheck());
            rule.Actions.Clear();
            Assert.Equal(Balance, Assert.Single(clone.Conditions).Subject);
            Assert.Equal(3m, Assert.Single(clone.Actions).Value);
        }

        // as version 5.1 saved it: one condition and one action, as properties of the rule
        const string OldSettings = """
            {"StrategyName":"Chain Reaction","StartAmount":1,"StartChance":50,"StartHigh":false,"Rules":[
            {"Enabled":true,"Subject":"Losses","Condition":"EveryStreakOf","Threshold":2,"Action":"IncreaseBetPercent","Value":100},
            {"Enabled":true,"Subject":"Wins","Condition":"Every","Threshold":1,"Action":"ResetBet","Value":0},
            {"Enabled":false,"Subject":"Bets","Condition":"Every","Threshold":1,"Action":"SetBet","Value":99},
            {"Enabled":true,"Subject":"Loss","Condition":"GreaterThanOrEqualTo","Threshold":4.5,"Action":"Stop","Value":0}],
            "StartRange":null,"Stats":null,"BetDelay":0,"MaintainBetDelay":false}
            """;

        [Fact]
        public void OldSettings_LoadIntoTheNewForm()
        {
            var old = JsonSerializer.Deserialize<ChainReaction>(OldSettings)!;

            Assert.Equal((1m, 50m, false), (old.StartAmount, old.StartChance, old.StartHigh));
            Assert.Equivalent(new[]
            {
                Rule(Losses, EveryStreakOf, 2, IncreaseBetPercent, 100),
                Rule(Wins, Every, 1, ResetBet),
                new ReactionRule(new ReactionCheck(Bets, Every, 1), new ReactionStep(SetBet, 99)) { Enabled = false },
                Rule(Loss, GreaterThanOrEqualTo, 4.5m, Stop),
            }, old.Rules, strict: true);
            Assert.All(old.Rules, r => Assert.Equal((ReactionMatch.All, false), (r.Match, r.SkipRest)));
        }

        [Fact]
        public void OldSettings_BetTheSame_AlsoAfterSavingThemAgain()
        {
            var old = JsonSerializer.Deserialize<ChainReaction>(OldSettings)!;
            foreach (var settings in new[] { old, JsonSerializer.Deserialize<ChainReaction>(JsonSerializer.Serialize(old))! })
            {
                _stats = new SessionStats();
                _stops.Clear();
                Assert.Equal(new[] { 1m, 1m, 2m, 1m, 1m, 2m, 2m, 4m }, Amounts(Create(settings.Rules.ToArray()), "LLWLLLL"));
                Assert.Equal("Chain Reaction rule: Loss GreaterThanOrEqualTo 4.5, Stop".Replace("4.5", 4.5m.ToString()), Assert.Single(_stops));
            }
        }

        [Fact]
        public void ANewRule_IsSavedWithEverythingInIt_AndWithoutTheOldProperties()
        {
            var rule = new ReactionRule(new ReactionCheck(Losses, Every, 2), new ReactionStep(BetHigh)) { Match = ReactionMatch.Any, SkipRest = true, Enabled = false };
            rule.Conditions.Add(new ReactionCheck(Variable, EqualTo, -3) { Variable = "round" });
            rule.Actions.Add(new ReactionStep(AddToVariable, -1) { Variable = "round" });

            string json = JsonSerializer.Serialize(rule);

            Assert.Equivalent(rule, JsonSerializer.Deserialize<ReactionRule>(json), strict: true);
            using var saved = JsonDocument.Parse(json);
            Assert.False(saved.RootElement.TryGetProperty("Subject", out _));
            Assert.False(saved.RootElement.TryGetProperty("Action", out _));
        }

        static ReactionRule Rule(ReactionMatch match, ReactionCheck[] checks, params ReactionStep[] steps)
            => new() { Match = match, Conditions = checks.ToList(), Actions = steps.ToList() };

        static ReactionCheck If(ReactionSubject subject, ReactionCondition condition, decimal threshold, string variable = "")
            => new(subject, condition, threshold) { Variable = variable };

        static ReactionStep Do(ReactionAction action, decimal value = 0, string variable = "") => new(action, value) { Variable = variable };

        [Theory]
        [InlineData(ReactionMatch.All, new[] { 1, 1, 1, 1, 2 })]
        [InlineData(ReactionMatch.Any, new[] { 1, 1, 2, 2, 3 })]
        public void SeveralConditions_AreJoined(ReactionMatch match, int[] expected)
        {
            var strategy = Create(Rule(match, new[] { If(Bets, Every, 2), If(Losses, Every, 2) }, Do(AddToBet, 1)));

            Assert.Equal(expected.Select(x => (decimal)x), Amounts(strategy, "WLWL"));
        }

        [Fact]
        public void ARuleWithoutConditionsOrActions_DoesNothing()
        {
            var strategy = Create(
                Rule(ReactionMatch.All, Array.Empty<ReactionCheck>(), Do(SetBet, 9)),
                Rule(ReactionMatch.Any, Array.Empty<ReactionCheck>(), Do(SetBet, 9)),
                Rule(ReactionMatch.All, new[] { If(Bets, Every, 1) }));

            Assert.Equal(new[] { 1m, 1m, 1m }, Amounts(strategy, "LW"));
        }

        [Fact]
        public void SeveralActions_RunInOrder()
        {
            var strategy = Create(Rule(ReactionMatch.All, new[] { If(Losses, Every, 1) }, Do(AddToBet, 1), Do(IncreaseBetPercent, 100), Do(SetChance, 20), Do(BetLow)));

            var next = Play(strategy, (PlaceDiceBet)strategy.Start(Games.Dice), false);

            Assert.Equal((4m, 20m, false), (next.Amount, next.Chance, next.High));
        }

        [Fact]
        public void SkipRest_LeavesOutTheRulesBelow_OnlyWhenTheRuleMatches()
        {
            var second = Rule(Losses, EveryStreakOf, 2, ResetBet);
            second.SkipRest = true;

            Assert.Equal(new[] { 1m, 2m, 1m, 2m }, Amounts(Create(second, Rule(Losses, Every, 1, AddToBet, 1)), "LLL"));
        }

        [Fact]
        public void BetAmountAndChance_AreWhatTheRulesAboveMadeThem()
        {
            var strategy = Create(
                Rule(Losses, Every, 1, IncreaseBetPercent, 100),
                Rule(BetAmount, GreaterThan, 4, ResetBet),
                Rule(Losses, Every, 1, AddToChance, 20),
                Rule(Chance, GreaterThanOrEqualTo, 90, ResetChance));

            var bet = (PlaceDiceBet)strategy.Start(Games.Dice);
            var seen = new List<(decimal, decimal)>();
            for (int i = 0; i < 4; i++)
            {
                bet = Play(strategy, bet, false);
                seen.Add((bet.Amount, bet.Chance));
            }

            Assert.Equal(new[] { (2m, 70m), (4m, 50m), (1m, 70m), (2m, 50m) }, seen);
        }

        [Fact]
        public void PartialProfit_GoesOnOverRuns()
        {
            _stats = new SessionStats { PartialProfit = 4, Profit = 4 };
            var strategy = Create(Rule(PartialProfit, GreaterThanOrEqualTo, 5, Stop));

            Amounts(strategy, "W");

            Assert.Single(_stops);
        }

        [Fact]
        public void LastRoll_IsTheRollMultiplierOrCard()
        {
            foreach (Bet bet in new Bet[] { new DiceBet { Roll = 7 }, new TwistBet { Roll = 7 }, new LimboBet { Result = 7 }, new CrashBet { Crash = 7 }, new HiLoBet { Result = 7 } })
            {
                bet.TotalAmount = 1;
                var strategy = Create(Rule(LastRoll, EqualTo, 7, SetBet, 3), Rule(LastRoll, GreaterThan, 7, SetBet, 9));
                strategy.Start(bet.Game);

                Assert.Equal(3m, strategy.CalculateNextBet(bet, false).Amount);
            }
        }

        [Fact]
        public void Variables_StartAtZero_AreSetAddedToAndCompared()
        {
            var strategy = Create(
                Rule(ReactionMatch.All, new[] { If(Losses, Every, 1) }, Do(AddToVariable, 2, "Step ")),
                Rule(ReactionMatch.All, new[] { If(Variable, GreaterThanOrEqualTo, 4, "step") }, Do(AddToBet, 1), Do(SetVariable, -2, "step")));

            Assert.Equal(new[] { 1m, 1m, 1m, 2m, 2m, 2m, 3m }, Amounts(strategy, "LWLLLL"));
        }

        [Fact]
        public void Variables_SurviveAReset_ButNotANewStart()
        {
            var strategy = Create(
                Rule(ReactionMatch.All, new[] { If(Bets, Every, 1) }, Do(AddProfitToVariable, 0, "won")),
                Rule(ReactionMatch.All, new[] { If(Variable, EqualTo, 2, "won") }, Do(SetBet, 9)));
            Play(strategy, (PlaceDiceBet)strategy.Start(Games.Dice), true);

            Assert.Equal(9m, Play(strategy, (PlaceDiceBet)strategy.RunReset(Games.Dice), true).Amount);

            Assert.Equal(1m, Play(strategy, (PlaceDiceBet)strategy.Start(Games.Dice), true).Amount);
        }

        [Fact]
        public void TreatingALostBetAsWon_AlsoUndoesVariables()
        {
            var strategy = Create(
                Rule(ReactionMatch.All, new[] { If(Bets, Every, 1) }, Do(AddToVariable, 1, "n")),
                Rule(ReactionMatch.All, new[] { If(Variable, EqualTo, 2, "n") }, Do(SetBet, 9)));
            Play(strategy, (PlaceDiceBet)strategy.Start(Games.Dice), false);

            // the variable goes back to 0 and is counted once, and asking again does not count at all
            Assert.Equal(1m, strategy.CalculateNextBet(_last, true).Amount);
            Assert.Equal(1m, strategy.CalculateNextBet(_last, true).Amount);
        }

        static readonly PlaceRangeDiceBet Inside = new(RangeDiceType.In, 1, 25, 75);

        PlaceRangeDiceBet NextRange(ChainReaction strategy, PlaceRangeDiceBet bet)
            => (PlaceRangeDiceBet)strategy.CalculateNextBet(new RangeDiceBet { TotalAmount = bet.Amount, Profit = -bet.Amount, Type = bet.Type, Min = bet.Min, Max = bet.Max, Min2 = bet.Min2, Max2 = bet.Max2 }, false);

        ChainReaction CreateRange(PlaceRangeDiceBet start, params ReactionRule[] rules)
        {
            _stats = new SessionStats { Bets = 1, Losses = 1, LossStreak = 1 };
            var strategy = Create(rules);
            strategy.StartRange = start;
            strategy.Config = new RangeDiceConfig { Edge = 1, MaxRoll = 100 };
            return strategy;
        }

        [Theory]
        [DecimalData(MoveRange, 10, 35, 85)]
        [DecimalData(MoveRange, 40, 50, 100)]
        [DecimalData(MoveRange, -40, 0, 50)]
        [DecimalData(WidenRange, 10, 20, 80)]
        [DecimalData(WidenRange, 0.03, 24.99, 75.02)]
        [DecimalData(WidenRange, 90, 0.5, 99.5)]
        [DecimalData(WidenRange, -10, 30, 70)]
        [DecimalData(WidenRange, -90, 49.99, 50.01)]
        [DecimalData(CentreRange, 0, 25, 75)]
        [DecimalData(ResetRange, 0, 25, 75)]
        public void RangeActions_ChangeTheRange(ReactionAction action, decimal value, decimal min, decimal max)
        {
            var strategy = CreateRange(Inside, Rule(Balance, GreaterThan, 0, action, value));

            var next = NextRange(strategy, (PlaceRangeDiceBet)strategy.RunReset(Games.RangeDice));

            Assert.Equal((RangeDiceType.In, min, max), (next.Type, next.Min, next.Max));
        }

        [Fact]
        public void AChangedRange_StaysUntilAReset_OrANewStartingRange()
        {
            var strategy = CreateRange(Inside, Rule(ReactionMatch.All, new[] { If(LastRoll, EqualTo, 0) }, Do(MoveRange, 5)));
            var bet = NextRange(strategy, NextRange(strategy, (PlaceRangeDiceBet)strategy.RunReset(Games.RangeDice)));
            Assert.Equal((35m, 85m), (bet.Min, bet.Max));

            strategy.StartRange = new PlaceRangeDiceBet(RangeDiceType.In, 1, 10, 20);
            bet = NextRange(strategy, bet);
            Assert.Equal((15m, 25m), (bet.Min, bet.Max));

            bet = (PlaceRangeDiceBet)strategy.RunReset(Games.RangeDice);
            Assert.Equal((10m, 20m), (bet.Min, bet.Max));
        }

        [Fact]
        public void TwoRanges_MoveTogether_AndDoNotGrowIntoEachOther()
        {
            var both = new PlaceRangeDiceBet(RangeDiceType.Double, 1, 10, 20, 24, 34);

            var moved = CreateRange(both, Rule(Balance, GreaterThan, 0, MoveRange, 90));
            var bet = NextRange(moved, (PlaceRangeDiceBet)moved.RunReset(Games.RangeDice));
            Assert.Equal((76m, 86m, 90m, 100m), (bet.Min, bet.Max, bet.Min2, bet.Max2));

            var wider = CreateRange(both, Rule(Balance, GreaterThan, 0, WidenRange, 90));
            bet = NextRange(wider, (PlaceRangeDiceBet)wider.RunReset(Games.RangeDice));
            Assert.Equal((8m, 22m, 22m, 36m), (bet.Min, bet.Max, bet.Min2, bet.Max2));
        }

        [Fact]
        public void RangeActions_DoNothingInOtherGames()
        {
            var strategy = Create(Rule(ReactionMatch.All, new[] { If(Losses, Every, 1) }, Do(MoveRange, 5), Do(WidenRange, 5), Do(CentreRange), Do(ResetRange)));
            strategy.StartRange = Inside;

            Assert.Equal(new[] { 1m, 1m, 1m }, Amounts(strategy, "LL"));
        }

        [Fact]
        public void EveryConditionFitsEitherCountsOrAmounts()
        {
            foreach (ReactionCondition condition in Enum.GetValues<ReactionCondition>())
                Assert.NotEqual(ReactionRule.Fits(condition, Bets), ReactionRule.Fits(condition, Profit));
        }
    }
}
