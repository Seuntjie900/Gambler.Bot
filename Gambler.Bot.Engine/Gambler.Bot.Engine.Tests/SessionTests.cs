using Gambler.Bot.Common.Enums;
using Gambler.Bot.Engine.Executors;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies;
using Microsoft.Extensions.Logging.Abstractions;
using static Gambler.Bot.Engine.Tests.Fixtures;

namespace Gambler.Bot.Engine.Tests;

public class BettingSessionTests
{
    static BettingSession Session(IBetExecutor executor, StubStrategy strategy, InternalBetSettings? settings = null, Games game = Games.Dice)
        => new(new BettingContext(executor, strategy, settings ?? new InternalBetSettings(), new SessionStats(true), game) { TrackBettingSpeed = false });

    [Fact]
    public async Task StopsAtTheBetLimit()
    {
        var executor = new FakeExecutor(true, false, true, false, true);
        SessionResult result = await Session(executor, new StubStrategy()).RunAsync(maxBets: 3);

        Assert.Equal(SessionEndReason.BetLimitReached, result.Reason);
        Assert.Equal(3, result.BetsPlaced);
        Assert.Equal(3, executor.Placed.Count);
    }

    [Fact]
    public async Task RaisesBetCompleted_ForEveryBet_WithItsNumber()
    {
        var session = Session(new FakeExecutor(true, false, true), new StubStrategy());
        var numbers = new List<long>();
        session.BetCompleted += (s, e) => numbers.Add(e.BetNumber);

        await session.RunAsync(maxBets: 3);

        Assert.Equal(new long[] { 1, 2, 3 }, numbers);
    }

    [Fact]
    public async Task PlacesTheBetsThePipelineChose()
    {
        var amounts = new Queue<decimal>(new[] { 2m, 4m, 8m });
        var strategy = new StubStrategy { Next = (b, w) => new PlaceDiceBet(amounts.Dequeue(), true, 49.5m) };
        var executor = new FakeExecutor(false, false, false);

        await Session(executor, strategy).RunAsync(maxBets: 3);

        Assert.Equal(new[] { 1m, 2m, 4m }, executor.Placed.Select(b => b.Amount));
    }

    [Fact]
    public async Task FailedBet_EndsTheSession_WithTheExecutorsReason()
    {
        var executor = new FakeExecutor(true, null) { FailWith = new BetFailure(ErrorType.BalanceTooLow, "Out of funds") };
        SessionResult result = await Session(executor, new StubStrategy()).RunAsync(maxBets: 5);

        Assert.Equal(SessionEndReason.BetFailed, result.Reason);
        Assert.Equal("Out of funds", result.Message);
        Assert.Equal(1, result.BetsPlaced);
    }

    [Fact]
    public async Task StopCondition_EndsAsStopped()
    {
        var settings = new InternalBetSettings { EnableStopAfterBets = true, StopAfterBets = 2 };
        SessionResult result = await Session(new FakeExecutor(true, true, true, true), new StubStrategy(), settings).RunAsync(maxBets: 10);

        Assert.Equal(SessionEndReason.Stopped, result.Reason);
        Assert.Equal(2, result.BetsPlaced);
    }

    [Fact]
    public async Task StrategyReturningNull_EndsAsError()
    {
        SessionResult result = await Session(new FakeExecutor(true, true), new StubStrategy { Next = (b, w) => null }).RunAsync(maxBets: 10);

        Assert.Equal(SessionEndReason.Error, result.Reason);
        Assert.Equal(BettingPipeline.StrategyReturnedNoBet, result.Message);
    }

    [Fact]
    public async Task NoFirstBet_Throws()
        => await Assert.ThrowsAsync<InvalidOperationException>(() => Session(new FakeExecutor(true), new StubStrategy { Reset = g => null }).RunAsync(1));

    [Fact]
    public async Task Cancelled_BeforeTheFirstBet()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        var executor = new FakeExecutor(true);

        SessionResult result = await Session(executor, new StubStrategy()).RunAsync(10, cancel.Token);

        Assert.Equal(SessionEndReason.Cancelled, result.Reason);
        Assert.Empty(executor.Placed);
    }

    [Fact]
    public async Task Cancelled_DuringTheSession()
    {
        using var cancel = new CancellationTokenSource();
        var session = Session(new FakeExecutor(true, true, true, true), new StubStrategy());
        session.BetCompleted += (s, e) => { if (e.BetNumber == 2) cancel.Cancel(); };

        SessionResult result = await session.RunAsync(10, cancel.Token);

        Assert.Equal(SessionEndReason.Cancelled, result.Reason);
        Assert.Equal(2, result.BetsPlaced);
    }

    [Fact]
    public async Task StrategyCanStopItself()
    {
        var strategy = new StubStrategy();
        strategy.Next = (b, w) => { strategy.RequestStop("enough"); return new PlaceDiceBet(1m, true, 49.5m); };

        SessionResult result = await Session(new FakeExecutor(true, true, true), strategy).RunAsync(10);

        Assert.Equal(SessionEndReason.Stopped, result.Reason);
        Assert.Equal("enough", result.Message);
        Assert.Equal(1, result.BetsPlaced);
    }

    [Fact]
    public async Task StrategyStop_IsIgnored_WhenStopConditionsAreOff()
    {
        var strategy = new StubStrategy();
        strategy.Next = (b, w) => { strategy.RequestStop("enough"); return new PlaceDiceBet(1m, true, 49.5m); };
        var session = Session(new FakeExecutor(true, true, true), strategy);
        session.Context.ApplyStopConditions = false;

        SessionResult result = await session.RunAsync(3);

        Assert.Equal(SessionEndReason.BetLimitReached, result.Reason);
    }

    [Fact]
    public async Task StrategyCanReadBalanceAndStats_DuringTheSession()
    {
        var strategy = new StubStrategy();
        decimal balance = 0;
        long bets = 0;
        var executor = new FakeExecutor(true, true);
        executor.SiteStats.Balance = 42m;
        strategy.Next = (b, w) => { if (bets == 0) { balance = strategy.SeenBalance; bets = strategy.Stats.Bets; } return new PlaceDiceBet(1m, true, 49.5m); };

        await Session(executor, strategy).RunAsync(2);

        Assert.Equal(42m, balance);
        Assert.Equal(1, bets);
    }

    [Fact]
    public async Task UnhooksTheStrategy_WhenItEnds()
    {
        var strategy = new StubStrategy();
        await Session(new FakeExecutor(true), strategy).RunAsync(1);

        Assert.Equal(0m, strategy.SeenBalance);
        Assert.Null(strategy.Stats);
    }

    [Fact]
    public async Task GameSwitch_GivesTheStrategyThatGamesSettings()
    {
        var strategy = new StubStrategy { Next = (b, w) => new PlaceLimboBet(1m, 2m) };
        var session = Session(new FakeExecutor(true, true, true), strategy);

        await session.RunAsync(2);

        Assert.Equal(Games.Limbo, session.Context.CurrentGame);
        Assert.Same(Site().GameSettings["Limbo"].GetType(), strategy.Config.GetType());
    }
}

public class StrategyCopiesTests
{
    [Fact]
    public void CopiesSettings_AndConfig_ButIsSeparate()
    {
        var source = new Martingale(NullLogger.Instance) { MinBet = 0.5m, BaseChance = 33m, Config = Limbo };
        var copy = (Martingale)StrategyCopies.Copy(source);

        Assert.NotSame(source, copy);
        Assert.Equal(0.5m, copy.MinBet);
        Assert.Equal(33m, copy.BaseChance);
        Assert.Same(source.Config, copy.Config);

        copy.MinBet = 9m;
        Assert.Equal(0.5m, source.MinBet);
    }

    [Fact]
    public void CopiesBetSettings_IncludingTriggers()
    {
        var source = new InternalBetSettings { EnableMaxBet = true, MaxBet = 3m };
        source.Triggers.Add(AtBets(TriggerAction.Stop, 4));

        InternalBetSettings copy = StrategyCopies.Copy(source);

        Assert.NotSame(source, copy);
        Assert.Equal(3m, copy.MaxBet);
        Assert.Equal(TriggerAction.Stop, Assert.Single(copy.Triggers).Action);
        copy.Triggers.Clear();
        Assert.Single(source.Triggers);
    }

    [Fact]
    public void NullStrategy_Throws() => Assert.Throws<ArgumentNullException>(() => StrategyCopies.Copy((Gambler.Bot.Strategies.Strategies.Abstractions.BaseStrategy)null!));
}

public class StreakRunnerTests
{
    static Martingale Martingale(decimal minBet = 1m) => new(NullLogger.Instance) { MinBet = minBet, Config = Dice };

    [Fact]
    public void OneResultPerOutcome_WhenNothingStops()
    {
        var results = StreakRunner.Run(new[] { true, false, false, true }, Site(), Martingale(), new InternalBetSettings(), Games.Dice, 100m);

        Assert.Equal(4, results.Count);
        Assert.Equal(new[] { 1, 2, 3, 4 }, results.Select(r => r.BetNumber));
        Assert.All(results, r => Assert.True(r.Placed));
    }

    [Fact]
    public void ProfitAndBalance_AddUp()
    {
        var results = StreakRunner.Run(new[] { false, false, true }, Site(), Martingale(), new InternalBetSettings(), Games.Dice, 100m);

        decimal running = 0;
        foreach (StreakResult result in results)
        {
            running += result.Profit;
            Assert.Equal(running, result.CumulativeProfit);
            Assert.Equal(100m + running, result.Balance);
        }
    }

    [Fact]
    public void DiceResults_HaveChanceDirectionAndPayout()
    {
        var result = StreakRunner.Run(new[] { true }, Site(), Martingale(), new InternalBetSettings(), Games.Dice, 100m).Single();

        Assert.Equal(49.5m, result.Chance);
        Assert.NotNull(result.High);
        Assert.Equal(2m, result.Payout);
    }

    [Fact]
    public void NegativeBalance_IsNoted()
    {
        var results = StreakRunner.Run(new[] { false, false }, Site(), Martingale(minBet: 3m), new InternalBetSettings(), Games.Dice, 4m);
        Assert.Contains("Balance below 0", results[1].Note);
    }

    [Fact]
    public void Actions_AreNoted()
    {
        var settings = new InternalBetSettings { EnableResetAfterLosses = true, ResetAfterLosses = 2 };
        settings.Triggers.Add(AtBets(TriggerAction.Bank, 1, 0.25m));
        var results = StreakRunner.Run(new[] { false, false, true }, Site(), Martingale(), settings, Games.Dice, 100m);

        Assert.Equal("Bank 0.25", results[0].Note);
        Assert.Equal("Reset", results[1].Note);
        Assert.Equal(1m, results[2].Amount);
    }

    [Fact]
    public void StopCondition_MarksTheRestAsNotPlaced()
    {
        var settings = new InternalBetSettings { EnableStopAfterBets = true, StopAfterBets = 2 };
        var results = StreakRunner.Run(new[] { true, true, true, true }, Site(), Martingale(), settings, Games.Dice, 100m);

        Assert.Equal(4, results.Count);
        Assert.Equal(new[] { true, true, false, false }, results.Select(r => r.Placed));
        Assert.False(string.IsNullOrEmpty(results[2].Note));
    }

    [Fact]
    public void ResetConditions_CanBeIgnored()
    {
        var settings = new InternalBetSettings { EnableResetAfterLosses = true, ResetAfterLosses = 1 };
        var results = StreakRunner.Run(new[] { false, false, false }, Site(), Martingale(), settings, Games.Dice, 100m, applyResetConditions: false);

        Assert.Equal(new[] { 1m, 2m, 4m }, results.Select(r => r.Amount));
    }

    [Fact]
    public void DoesNotChangeTheLiveStrategyOrSettings()
    {
        var strategy = Martingale();
        var settings = new InternalBetSettings();
        StreakRunner.Run(new[] { false, false, false }, Site(), strategy, settings, Games.Dice, 100m);

        Assert.Equal(0m, strategy.Amount);
        Assert.Empty(settings.Triggers);
    }

    [Fact]
    public void StrategyError_Throws()
        => Assert.Throws<InvalidOperationException>(() =>
            StreakRunner.Run(new[] { true, true }, Site(), new FailingStrategy(), new InternalBetSettings(), Games.Dice, 100m));

    [Fact]
    public void NoOutcomes_NoResults()
        => Assert.Empty(StreakRunner.Run(Array.Empty<bool>(), Site(), Martingale(), new InternalBetSettings(), Games.Dice, 100m));
}
