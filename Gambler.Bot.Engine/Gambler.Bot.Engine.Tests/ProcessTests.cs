using Gambler.Bot.Engine.Executors;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Strategies.Helpers;
using static Gambler.Bot.Engine.Tests.Fixtures;

namespace Gambler.Bot.Engine.Tests;

/// <summary>How the steps of <see cref="BettingPipeline.ProcessAsync"/> work together.</summary>
public class ProcessTests
{
    [Fact]
    public async Task OrdinaryBet_CountsIt_AndReturnsTheStrategysNextBet()
    {
        var strategy = new StubStrategy { Next = (b, w) => new PlaceDiceBet(4m, true, 49.5m) };
        var context = Context(new FakeExecutor(), strategy);

        BetDecision decision = await BettingPipeline.ProcessAsync(context, DiceBet(false));

        Assert.False(decision.Stop);
        Assert.False(decision.WasReset);
        Assert.Equal(4m, decision.NextBet!.Amount);
        Assert.Equal(1, context.Stats.Bets);
        Assert.Equal(1, context.Stats.Losses);
    }

    [Fact]
    public async Task Stop_MeansNoNextBet_AndTheStrategyIsNotAsked()
    {
        var strategy = new StubStrategy();
        var context = Context(new FakeExecutor(), strategy, new InternalBetSettings { EnableStopAfterBets = true, StopAfterBets = 1 });

        BetDecision decision = await BettingPipeline.ProcessAsync(context, DiceBet(true));

        Assert.True(decision.Stop);
        Assert.False(decision.StopIsError);
        Assert.Null(decision.NextBet);
        Assert.Equal(0, strategy.NextCalls);
    }

    [Fact]
    public async Task ActionsStillRun_WhenTheSameBetStops()
    {
        var settings = new InternalBetSettings { EnableStopAfterBets = true, StopAfterBets = 1 };
        settings.Triggers.Add(AtBets(TriggerAction.Bank, 1, 5m));
        var executor = new FakeExecutor();
        var context = Context(executor, new StubStrategy(), settings);

        BetDecision decision = await BettingPipeline.ProcessAsync(context, DiceBet(true));

        Assert.True(decision.Stop);
        Assert.Equal("Bank 5", Assert.Single(executor.Calls));
    }

    [Fact]
    public async Task Reset_GetsLimitsAndHighLowSwitch()
    {
        var settings = new InternalBetSettings
        {
            EnableResetAfterLosses = true, ResetAfterLosses = 1,
            EnableSwitchLosses = true, SwitchLosses = 1,
            EnableMinBet = true, MinBet = 2m,
        };
        var strategy = new StubStrategy { Reset = g => new PlaceDiceBet(0.1m, true, 49.5m) };
        var context = Context(new FakeExecutor(), strategy, settings);

        BetDecision decision = await BettingPipeline.ProcessAsync(context, DiceBet(false, high: true));

        var next = Assert.IsType<PlaceDiceBet>(decision.NextBet);
        Assert.True(decision.WasReset);
        Assert.Equal(2m, next.Amount);
        Assert.False(next.High);
        Assert.Equal(0, strategy.NextCalls);
    }

    [Fact]
    public async Task ResetFromATrigger_IsRecordedOnce_EvenWithAConditionToo()
    {
        var settings = new InternalBetSettings { EnableResetAfterBets = true, ResetAfterBets = 1 };
        settings.Triggers.Add(AtBets(TriggerAction.Reset, 1));
        var strategy = new StubStrategy();
        var context = Context(new FakeExecutor(), strategy, settings);

        BetDecision decision = await BettingPipeline.ProcessAsync(context, DiceBet(false));

        Assert.Equal(BetActionType.Reset, Assert.Single(decision.Actions).Type);
        Assert.Equal(1, strategy.ResetCalls);
    }

    [Fact]
    public async Task StrategyReturningNull_IsAnErrorStop()
    {
        var context = Context(new FakeExecutor(), new StubStrategy { Next = (b, w) => null });

        BetDecision decision = await BettingPipeline.ProcessAsync(context, DiceBet(true));

        Assert.True(decision.Stop);
        Assert.True(decision.StopIsError);
        Assert.Equal(BettingPipeline.StrategyReturnedNoBet, decision.StopReason);
    }

    [Fact]
    public async Task StrategyThrowing_IsNotSwallowed()
    {
        var context = Context(new FakeExecutor(), new FailingStrategy());
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await BettingPipeline.ProcessAsync(context, DiceBet(true)));
    }

    [Fact]
    public async Task StrategySeesTheBetAlreadyCounted()
    {
        int betsSeen = -1;
        var strategy = new StubStrategy();
        var context = Context(new FakeExecutor(), strategy);
        strategy.Next = (b, w) => { betsSeen = (int)context.Stats.Bets; return new PlaceDiceBet(1m, true, 49.5m); };

        await BettingPipeline.ProcessAsync(context, DiceBet(true));

        Assert.Equal(1, betsSeen);
    }

    [Fact]
    public async Task NotificationsFire_AndDoNotStopBetting()
    {
        var context = Context(new FakeExecutor(), new StubStrategy());
        int raised = 0;
        context.NotificationTriggers = new[] { AtBets(TriggerAction.Chime, 1) };
        context.OnNotification = t => { raised++; return Task.CompletedTask; };

        BetDecision decision = await BettingPipeline.ProcessAsync(context, DiceBet(true));

        Assert.Equal(1, raised);
        Assert.False(decision.Stop);
    }

    [Fact]
    public async Task BusySite_Stops()
    {
        var context = Context(new FakeExecutor { IsBusy = true }, new StubStrategy());
        BetDecision decision = await BettingPipeline.ProcessAsync(context, DiceBet(true));
        Assert.Equal(BettingPipeline.SiteBusy, decision.StopReason);
    }
}

public class BetTimingTests
{
    [Fact]
    public void NoDelays_IsZero() => Assert.Equal(0m, BetTiming.DelayBeforeNextBet(0, 0, 0, 0, 0));

    [Fact]
    public void SiteTimeToBet_IsNotReducedByTimePassed()
        => Assert.Equal(300m, BetTiming.DelayBeforeNextBet(300, 0, 0, 0, 1000));

    [Fact]
    public void BetDelay_CountsFromThePreviousBet()
        => Assert.Equal(400m, BetTiming.DelayBeforeNextBet(0, 500, 0, 0, 100));

    [Fact]
    public void StrategyDelay_CountsFromThePreviousBet()
        => Assert.Equal(150m, BetTiming.DelayBeforeNextBet(0, 0, 200, 0, 50));

    [Theory]
    [InlineData(2, 0, 500)]     // 2 bets/s: 500ms apart
    [InlineData(2, 200, 300)]
    [InlineData(4, 1000, 0)]    // already waited long enough
    public void BotSpeed(decimal betsPerSecond, decimal msSinceLastBet, decimal expected)
        => Assert.Equal(expected, BetTiming.DelayBeforeNextBet(0, 0, 0, betsPerSecond, msSinceLastBet));

    [Fact]
    public void TheLongestDelayWins()
        => Assert.Equal(900m, BetTiming.DelayBeforeNextBet(100, 1000, 300, 2, 100));

    [Fact]
    public void NeverNegative()
        => Assert.Equal(0m, BetTiming.DelayBeforeNextBet(-5, 10, 10, 1, 5000));

    [Fact]
    public void BetDelay_IsNotSwallowedByOperatorPrecedence()
        // the old live loop computed "BetDelay ?? 0 - elapsed", which ignored the elapsed time
        => Assert.Equal(0m, BetTiming.DelayBeforeNextBet(0, 100, 0, 0, 5000));
}
