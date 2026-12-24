using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Handlers;
using Gambler.Bot.Common.Games.HiLo;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.RangeDice;
using Gambler.Bot.Common.Games.Twist;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Strategies.Helpers;
using Xunit;
using static Gambler.Bot.Engine.Tests.Fixtures;

namespace Gambler.Bot.Engine.Tests;

public class OppositeWinsTests
{
    [Theory]
    [InlineData(true, 5, 10, true)]     // high lost, low would have won
    [InlineData(true, 50, 10, false)]   // neither side
    [InlineData(true, 95, 10, false)]   // high won, low would not have
    [InlineData(false, 95, 10, true)]
    [InlineData(false, 5, 10, false)]
    [InlineData(true, 50, 60, true)]    // both sides
    [InlineData(false, 10, 10, false)]  // exactly on low's edge: low loses
    [InlineData(true, 10, 10, false)]
    public void DiceAndTwist_LookAtTheOtherSideOfTheRoll(bool high, double roll, double chance, bool expected)
    {
        var dice = new DiceBet { High = high, Roll = (decimal)roll, Chance = (decimal)chance };
        var twist = new TwistBet { High = high, Roll = (decimal)roll, Chance = (decimal)chance };

        Assert.Equal(expected, GameHandlers.For(dice).OppositeWins(dice, Dice));
        Assert.Equal(expected, GameHandlers.For(twist).OppositeWins(twist, Twist));
        // the same answer as the bet itself gives when it is placed on the other side
        Assert.Equal(expected, new DiceBet { High = !high, Roll = dice.Roll, Chance = dice.Chance }.GetWin(Dice));
        Assert.Equal(expected, new TwistBet { High = !high, Roll = twist.Roll, Chance = twist.Chance }.GetWin(Twist));
    }

    [Fact]
    public void HiLo_IsTheBetTheOtherSideWouldHavePlaced()
    {
        foreach (bool equalLoses in new[] { true, false })
        foreach (bool high in new[] { true, false })
        for (int ranks = 1; ranks <= HiLoCards.MaxWinningRanks; ranks++)
        for (int drawn = 1; drawn <= HiLoCards.Ranks; drawn++)
        {
            var config = new HiLoConfig { EqualLoses = equalLoses };
            var bet = new HiLoBet { High = high, Card = HiLoCards.StartCard(ranks, high, equalLoses), Result = drawn };
            bool expected = HiLoCards.Wins(HiLoCards.StartCard(ranks, !high, equalLoses), drawn, !high, equalLoses);

            Assert.Equal(expected, GameHandlers.For(bet).OppositeWins(bet, config));
        }
    }

    [Fact]
    public void GamesWithoutAnotherSide_AndMissingInformation_AreUnknown()
    {
        Assert.Null(GameHandlers.For(Games.Limbo).OppositeWins(new LimboBet(), Limbo));
        Assert.Null(GameHandlers.For(Games.Crash).OppositeWins(new CrashBet(), null));
        Assert.Null(GameHandlers.For(Games.RangeDice).OppositeWins(new RangeDiceBet(), new RangeDiceConfig()));
        Assert.Null(GameHandlers.For(Games.Dice).OppositeWins(new DiceBet(), null));
        Assert.Null(GameHandlers.For(Games.HiLo).OppositeWins(new HiLoBet(), new HiLoConfig()));
        Assert.Null(BettingPipeline.OppositeWins(new DiceBet(), null));
        Assert.Equal(new[] { Games.Dice, Games.HiLo, Games.Twist },
            GameHandlers.All.Where(h => h.CanTrackOpposite).Select(h => h.Game).OrderBy(g => g.ToString()));
    }
}

public class OppositeSideStatsTests
{
    // At 10%: 5 wins low, 95 wins high, 50 wins neither.
    static Bet Roll(decimal roll, bool high = true)
    {
        var bet = new DiceBet { High = high, Roll = roll, Chance = 10, TotalAmount = 1 };
        bet.IsWin = bet.GetWin(Dice);
        bet.Profit = bet.IsWin ? 8.9m : -1;
        return bet;
    }

    static BettingContext Session(InternalBetSettings? settings = null) => Context(new FakeExecutor(), new StubStrategy(), settings);

    static Trigger WhenMissed(TriggerComparison comparison, decimal target, TriggerAction action = TriggerAction.Stop)
        => Fixtures.Trigger(action, "SessionStats.MissedOppositeHits", comparison, target);

    [Fact]
    public void CountsOverTheLosingStreak_AndStartsAgainAfterAWin()
    {
        var context = Session();
        var counts = new List<long?>();
        foreach (decimal roll in new[] { 5m, 50m, 5m, 95m, 5m })
        {
            context.Counted(Roll(roll));
            counts.Add(context.Stats.MissedOppositeHits);
        }

        Assert.Equal(new long?[] { 1, 1, 2, 0, 1 }, counts);
        Assert.Equal(3, context.Stats.OppositeWins);
    }

    [Fact]
    public void ChangingSide_StartsAgain()
    {
        var context = Session();
        context.Counted(Roll(5));
        context.Counted(Roll(5));
        context.Counted(Roll(50, high: false));
        Assert.Equal(0, context.Stats.MissedOppositeHits);
        context.Counted(Roll(95, high: false));
        Assert.Equal(1, context.Stats.MissedOppositeHits);
    }

    [Fact]
    public void AGameThatCannotTell_ClearsTheCounts_AndNoTriggerFires()
    {
        var context = Session();
        context.Counted(Roll(5));
        context.Counted(LimboBet(false));

        Assert.Null(context.Stats.MissedOppositeHits);
        Assert.Null(context.Stats.OppositeWins);
        foreach (TriggerComparison comparison in Enum.GetValues<TriggerComparison>())
        foreach (decimal target in new[] { 1m, 5m })
            Assert.False(WhenMissed(comparison, target).CheckNotification(context.Stats, new SiteStats()));
        Assert.False(WhenMissed(TriggerComparison.Equals, 0).CheckNotification(context.Stats, new SiteStats()));

        // also when it is what another stat is compared with
        var against = Fixtures.Trigger(TriggerAction.Stop, "SessionStats.Bets", TriggerComparison.LargerThan, 0);
        against.Target = "SessionStats.MissedOppositeHits";
        foreach (CompareAgainst type in new[] { CompareAgainst.Property, CompareAgainst.Percentage })
        {
            against.TargetType = type;
            Assert.False(against.CheckNotification(context.Stats, new SiteStats()));
        }

        context.Counted(Roll(5));
        Assert.Equal(1, context.Stats.MissedOppositeHits);
    }

    [Fact]
    public void TheCountsReachScripts()
    {
        var context = Session();
        context.Counted(Roll(5));
        Assert.Equal(1, CopyHelper.CreateCopy(context.Stats).MissedOppositeHits);
    }

    [Fact]
    public async Task SwitchSetting_SwitchesOncePerThreshold()
    {
        var context = Session(new InternalBetSettings { EnableSwitchOppositeHits = true, SwitchOppositeHits = 2 });

        var first = await BettingPipeline.ProcessAsync(context, Roll(5));
        var second = await BettingPipeline.ProcessAsync(context, Roll(5));
        var third = await BettingPipeline.ProcessAsync(context, Roll(95, high: false));

        Assert.True(((PlaceDiceBet)first.NextBet!).High);
        Assert.False(((PlaceDiceBet)second.NextBet!).High);
        Assert.Equal(1, context.Stats.MissedOppositeHits);
        Assert.False(BettingPipeline.ApplyHighLowSwitch(context, Roll(95, high: false), new PlaceDiceBet(1, false, 10)));
        Assert.NotNull(third.NextBet);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // together with a setting that also switches: still one switch
    public async Task SwitchTrigger_SwitchesTheNextBet(bool alsoSetting)
    {
        var settings = new InternalBetSettings { EnableSwitchLosses = alsoSetting, SwitchLosses = 1 };
        settings.Triggers.Add(WhenMissed(TriggerComparison.LargerOrEqualTo, 1, TriggerAction.Switch));
        var context = Session(settings);

        BetDecision decision = await BettingPipeline.ProcessAsync(context, Roll(5));

        Assert.False(((PlaceDiceBet)decision.NextBet!).High);
        Assert.False(((StubStrategy)context.Strategy).HighSetTo);
    }

    [Fact]
    public async Task SwitchTrigger_LeavesGamesWithoutASide()
    {
        var settings = new InternalBetSettings();
        settings.Triggers.Add(AtBets(TriggerAction.Switch, 1));
        var strategy = new StubStrategy { Next = (bet, win) => new PlaceLimboBet(1, 2) };
        var context = Context(new FakeExecutor(), strategy, settings, Games.Limbo);

        BetDecision decision = await BettingPipeline.ProcessAsync(context, LimboBet(false));

        Assert.IsType<PlaceLimboBet>(decision.NextBet);
        Assert.Null(strategy.HighSetTo);
    }

    [Fact]
    public void TheStreakTable_DoesNotSwitchOnMadeUpRolls()
    {
        var strategy = new Strategies.Strategies.Martingale();
        var settings = new InternalBetSettings { EnableSwitchOppositeHits = true, SwitchOppositeHits = 1 };

        var results = StreakRunner.Run(new[] { false, false, false }, Site(), strategy, settings, Games.Dice, 100);

        Assert.Single(results.Select(r => r.High).Distinct());
    }
}
