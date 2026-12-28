using Gambler.Bot.Engine.Executors;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.RangeDice;
using Gambler.Bot.Common.Games.Twist;
using Gambler.Bot.Strategies.Helpers;
using static Gambler.Bot.Engine.Tests.Fixtures;
using static Gambler.Bot.Strategies.Helpers.InternalBetSettings;

namespace Gambler.Bot.Engine.Tests;

public class ApplyBetLimitsTests
{
    [Theory]
    [DecimalData(5, 2, 2)]   // above max: clamped
    [DecimalData(1, 2, 1)]   // below max: unchanged
    [DecimalData(2, 2, 2)]   // at max: unchanged
    public void MaxBet(decimal amount, decimal max, decimal expected)
    {
        var bet = new PlaceDiceBet(amount, true, 49.5m);
        BettingPipeline.ApplyBetLimits(bet, new InternalBetSettings { EnableMaxBet = true, MaxBet = max });
        Assert.Equal(expected, bet.Amount);
    }

    [Theory]
    [DecimalData(0.5, 1, 1)]
    [DecimalData(3, 1, 3)]
    public void MinBet(decimal amount, decimal min, decimal expected)
    {
        var bet = new PlaceDiceBet(amount, true, 49.5m);
        BettingPipeline.ApplyBetLimits(bet, new InternalBetSettings { EnableMinBet = true, MinBet = min });
        Assert.Equal(expected, bet.Amount);
    }

    [Fact]
    public void DisabledLimits_AreIgnored()
    {
        var bet = new PlaceDiceBet(50m, true, 49.5m);
        BettingPipeline.ApplyBetLimits(bet, new InternalBetSettings { MaxBet = 1m, MinBet = 100m });
        Assert.Equal(50m, bet.Amount);
    }

    [Fact]
    public void MinBetWins_WhenMinIsAboveMax()
    {
        var bet = new PlaceDiceBet(5m, true, 49.5m);
        BettingPipeline.ApplyBetLimits(bet, new InternalBetSettings { EnableMaxBet = true, MaxBet = 1m, EnableMinBet = true, MinBet = 2m });
        Assert.Equal(2m, bet.Amount);
    }

    [Fact]
    public void WorksForEveryGame()
    {
        var settings = new InternalBetSettings { EnableMaxBet = true, MaxBet = 1m };
        PlaceBet[] bets = { new PlaceLimboBet(9m, 2m), new PlaceTwistBet(9m, true, 49.5m), new PlaceRangeDiceBet(RangeDiceType.In, 9m, 10, 20) };
        foreach (PlaceBet bet in bets)
            BettingPipeline.ApplyBetLimits(bet, settings);
        Assert.All(bets, b => Assert.Equal(1m, b.Amount));
    }
}

public class SetDirectionTests
{
    [Theory]
    [DecimalData(true)]
    [DecimalData(false)]
    public void Dice(bool high)
    {
        var bet = new PlaceDiceBet(1m, !high, 49.5m);
        BettingPipeline.SetDirection(bet, high);
        Assert.Equal(high, bet.High);
    }

    [Theory]
    [DecimalData(true)]
    [DecimalData(false)]
    public void Twist(bool high)
    {
        var bet = new PlaceTwistBet(1m, !high, 49.5m);
        BettingPipeline.SetDirection(bet, high);
        Assert.Equal(high, bet.High);
    }

    [Theory]
    [DecimalData(RangeDiceType.In, RangeDiceType.Out)]
    [DecimalData(RangeDiceType.Out, RangeDiceType.In)]
    public void RangeDice_FlipsInsideAndOutside(RangeDiceType from, RangeDiceType to)
    {
        var bet = new PlaceRangeDiceBet(from, 1m, 10, 20);
        BettingPipeline.SetDirection(bet, true);
        Assert.Equal(to, bet.Type);
    }

    [Fact]
    public void Limbo_IsLeftAlone()
    {
        var bet = new PlaceLimboBet(1m, 2m);
        BettingPipeline.SetDirection(bet, true);
        Assert.Equal(2m, bet.Payout);
    }
}

public class ApplyHighLowSwitchTests
{
    [Fact]
    public void SwitchOnLoss_FlipsTheNextBet_AndTellsTheStrategy()
    {
        var strategy = new StubStrategy();
        var context = Context(new FakeExecutor(), strategy, new InternalBetSettings { EnableSwitchLosses = true, SwitchLosses = 1 });
        Bet lost = context.Counted(DiceBet(win: false, high: true));
        var next = new PlaceDiceBet(1m, true, 49.5m);

        Assert.True(BettingPipeline.ApplyHighLowSwitch(context, lost, next));
        Assert.False(next.High);
        Assert.False(strategy.HighSetTo);
    }

    [Fact]
    public void NoSwitchSetting_LeavesTheBet()
    {
        var strategy = new StubStrategy();
        var context = Context(new FakeExecutor(), strategy);
        Bet lost = context.Counted(DiceBet(win: false, high: true));
        var next = new PlaceDiceBet(1m, true, 49.5m);

        Assert.False(BettingPipeline.ApplyHighLowSwitch(context, lost, next));
        Assert.True(next.High);
        Assert.Null(strategy.HighSetTo);
    }

    [Fact]
    public void SwitchEveryTwoWins_OnlyFiresOnTheSecond()
    {
        var context = Context(new FakeExecutor(), new StubStrategy(), new InternalBetSettings { EnableSwitchWins = true, SwitchWins = 2 });
        var next = new PlaceDiceBet(1m, true, 49.5m);

        Assert.False(BettingPipeline.ApplyHighLowSwitch(context, context.Counted(DiceBet(true)), next));
        Assert.True(BettingPipeline.ApplyHighLowSwitch(context, context.Counted(DiceBet(true)), next));
    }

    [Fact]
    public void LimboBets_NeverSwitch()
    {
        var context = Context(new FakeExecutor(), new StubStrategy(), new InternalBetSettings { EnableSwitchLosses = true, SwitchLosses = 1 }, Games.Limbo);
        Assert.False(BettingPipeline.ApplyHighLowSwitch(context, context.Counted(LimboBet(false)), new PlaceLimboBet(1m, 2m)));
    }
}

public class CountBetTests
{
    [Fact]
    public void UpdatesSessionStats_ByDefault()
    {
        var context = Context(new FakeExecutor(), new StubStrategy());
        BettingPipeline.CountBet(context, DiceBet(true, amount: 2m));
        BettingPipeline.CountBet(context, DiceBet(false, amount: 3m));

        Assert.Equal(2, context.Stats.Bets);
        Assert.Equal(1, context.Stats.Wins);
        Assert.Equal(1, context.Stats.Losses);
        Assert.Equal(5m, context.Stats.Wagered);
    }

    [Fact]
    public void UsesTheCountHook_WhenSet()
    {
        var context = Context(new FakeExecutor(), new StubStrategy());
        var counted = new List<(Bet, bool)>();
        context.CountBet = (bet, win) => counted.Add((bet, win));
        Bet bet = DiceBet(true);

        BettingPipeline.CountBet(context, bet);

        Assert.Equal((bet, true), Assert.Single(counted));
        Assert.Equal(0, context.Stats.Bets);
    }
}

public class ConditionStepTests
{
    [Fact]
    public void PostStats_ResetAfterLosses()
    {
        var context = Context(new FakeExecutor(), new StubStrategy(), new InternalBetSettings { EnableResetAfterLosses = true, ResetAfterLosses = 2 });
        var state = new BetProcessingState();

        BettingPipeline.CheckPostStatsConditions(context, context.Counted(DiceBet(false)), state);
        Assert.False(state.Reset);
        BettingPipeline.CheckPostStatsConditions(context, context.Counted(DiceBet(false)), state);
        Assert.True(state.Reset);
        Assert.Null(state.StopReason);
    }

    [Fact]
    public void PostStats_StopAfterBets_UsesTheSettingsReason()
    {
        var context = Context(new FakeExecutor(), new StubStrategy(), new InternalBetSettings { EnableStopAfterBets = true, StopAfterBets = 1 });
        var state = new BetProcessingState();

        BettingPipeline.CheckPostStatsConditions(context, context.Counted(DiceBet(true)), state);

        Assert.StartsWith("Stop after 1 bets", state.StopReason);
    }

    [Fact]
    public void PostStats_RespectsApplyFlags()
    {
        var settings = new InternalBetSettings { EnableStopAfterBets = true, StopAfterBets = 1, EnableResetAfterBets = true, ResetAfterBets = 1 };
        var context = Context(new FakeExecutor(), new StubStrategy(), settings);
        context.ApplyStopConditions = false;
        context.ApplyResetConditions = false;
        var state = new BetProcessingState();

        BettingPipeline.CheckPostStatsConditions(context, context.Counted(DiceBet(true)), state);

        Assert.False(state.Reset);
        Assert.Null(state.StopReason);
    }

    [Fact]
    public void PostStats_UpperBalanceLimit_Stops()
    {
        var executor = new FakeExecutor();
        executor.SiteStats.Balance = 150m;
        var settings = new InternalBetSettings { EnableUpperLimit = true, UpperLimitCompare = "Balance", UpperLimitAction = LimitAction.Stop, UpperLimit = 120m };
        var context = Context(executor, new StubStrategy(), settings);
        var state = new BetProcessingState();

        BettingPipeline.CheckPostStatsConditions(context, context.Counted(DiceBet(true)), state);

        Assert.NotNull(state.StopReason);
    }

    [Fact]
    public void PreStats_HasNoConditionsYet()
    {
        var settings = new InternalBetSettings { EnableStopAfterBets = true, StopAfterBets = 0, EnableResetAfterBets = true, ResetAfterBets = 1 };
        var context = Context(new FakeExecutor(), new StubStrategy(), settings);
        var state = new BetProcessingState();

        BettingPipeline.CheckPreStatsConditions(context, DiceBet(true), state);

        Assert.False(state.Reset);
        Assert.Null(state.StopReason);
    }

    [Fact]
    public void FinalStop_StopOnWin_OnlyOnAWin()
    {
        var context = Context(new FakeExecutor(), new StubStrategy());
        context.StopOnWin = true;

        var afterLoss = new BetProcessingState();
        BettingPipeline.CheckFinalStop(context, DiceBet(false), afterLoss);
        var afterWin = new BetProcessingState();
        BettingPipeline.CheckFinalStop(context, DiceBet(true), afterWin);

        Assert.Null(afterLoss.StopReason);
        Assert.Equal(BettingPipeline.StopOnWinReason, afterWin.StopReason);
    }

    [Fact]
    public void FinalStop_StopOnLoss_OnlyOnALoss()
    {
        var context = Context(new FakeExecutor(), new StubStrategy());
        context.StopOnLoss = true;

        var afterWin = new BetProcessingState();
        BettingPipeline.CheckFinalStop(context, DiceBet(true), afterWin);
        var afterLoss = new BetProcessingState();
        BettingPipeline.CheckFinalStop(context, DiceBet(false), afterLoss);

        Assert.Null(afterWin.StopReason);
        Assert.Equal(BettingPipeline.StopOnLossReason, afterLoss.StopReason);
    }

    [Theory]
    [DecimalData(true)]
    [DecimalData(false)]
    public void FinalStop_BothArmed_StopsOnEitherResult(bool win)
    {
        var context = Context(new FakeExecutor(), new StubStrategy());
        context.StopOnWin = context.StopOnLoss = true;

        var state = new BetProcessingState();
        BettingPipeline.CheckFinalStop(context, DiceBet(win), state);

        Assert.Equal(win ? BettingPipeline.StopOnWinReason : BettingPipeline.StopOnLossReason, state.StopReason);
    }

    [Fact]
    public void FinalStop_SiteBusy()
    {
        var context = Context(new FakeExecutor { IsBusy = true }, new StubStrategy());
        var state = new BetProcessingState();
        BettingPipeline.CheckFinalStop(context, DiceBet(false), state);
        Assert.Equal(BettingPipeline.SiteBusy, state.StopReason);
    }

    [Fact]
    public void State_KeepsTheFirstStopReason()
    {
        var state = new BetProcessingState();
        state.Stop("first");
        state.Stop("second");
        Assert.Equal("first", state.StopReason);
    }

    [Theory]
    [DecimalData(null)]
    [DecimalData("")]
    [DecimalData("   ")]
    public void StopText_FillsInAnEmptyReason(string? reason)
        => Assert.Equal(BettingPipeline.DefaultStopReason, BettingPipeline.StopText(reason));
}

public class TriggerStepTests
{
    static async Task<(FakeExecutor executor, BetDecision decision, BetProcessingState state, BettingContext context)> Run(params Trigger[] triggers)
    {
        var executor = new FakeExecutor();
        var settings = new InternalBetSettings();
        foreach (Trigger trigger in triggers)
            settings.Triggers.Add(trigger);
        var context = Context(executor, new StubStrategy(), settings);
        context.Counted(DiceBet(true));
        var decision = new BetDecision();
        var state = new BetProcessingState();
        await BettingPipeline.RunBetTriggersAsync(context, decision, state);
        return (executor, decision, state, context);
    }

    [Fact]
    public async Task EveryActionReachesTheExecutor()
    {
        var (executor, decision, _, _) = await Run(
            AtBets(TriggerAction.Withdraw, 1, 1m, "wallet"),
            AtBets(TriggerAction.Bank, 1, 2m),
            AtBets(TriggerAction.Invest, 1, 3m),
            AtBets(TriggerAction.Tip, 1, 4m, "friend"),
            AtBets(TriggerAction.ResetSeed, 1));

        Assert.Equal(new[] { "Withdraw wallet 1", "Bank 2", "Invest 3", "Tip friend 4", "ResetSeed" }, executor.Calls);
        Assert.Equal(new[] { BetActionType.Withdraw, BetActionType.Bank, BetActionType.Invest, BetActionType.Tip, BetActionType.ResetSeed },
            decision.Actions.Select(a => a.Type));
        Assert.Equal("wallet", decision.Actions[0].Destination);
        Assert.Equal("friend", decision.Actions[3].Destination);
    }

    [Fact]
    public async Task FailedActions_AreRecordedAsFailed()
    {
        var executor = new FakeExecutor { ActionsSucceed = false };
        var settings = new InternalBetSettings();
        settings.Triggers.Add(AtBets(TriggerAction.Bank, 1, 2m));
        var context = Context(executor, new StubStrategy(), settings);
        context.Counted(DiceBet(true));
        var decision = new BetDecision();

        await BettingPipeline.RunBetTriggersAsync(context, decision, new BetProcessingState());

        Assert.False(Assert.Single(decision.Actions).Succeeded);
    }

    [Fact]
    public async Task ResetAndStopTriggers_SetTheState()
    {
        var (_, decision, state, _) = await Run(AtBets(TriggerAction.Reset, 1), AtBets(TriggerAction.Stop, 1));

        Assert.True(state.Reset);
        Assert.StartsWith("Stop trigger fired", state.StopReason);
        Assert.Empty(decision.Actions);
    }

    [Fact]
    public async Task DisabledTriggers_AreSkipped()
    {
        var trigger = AtBets(TriggerAction.Bank, 1, 2m);
        trigger.Enabled = false;
        var (executor, decision, _, _) = await Run(trigger);
        Assert.Empty(executor.Calls);
        Assert.Empty(decision.Actions);
    }

    [Fact]
    public async Task TriggersThatDoNotMatch_AreSkipped()
    {
        var (executor, _, _, _) = await Run(AtBets(TriggerAction.Bank, 5, 2m));
        Assert.Empty(executor.Calls);
    }

    [Theory]
    [DecimalData(TriggerComparison.LargerThan, 0, true)]
    [DecimalData(TriggerComparison.LargerThan, 1, false)]
    [DecimalData(TriggerComparison.SmallerThan, 2, true)]
    [DecimalData(TriggerComparison.LargerOrEqualTo, 1, true)]
    [DecimalData(TriggerComparison.SmallerOrEqualTo, 0, false)]
    [DecimalData(TriggerComparison.Modulus, 1, true)]
    public async Task Comparisons(TriggerComparison comparison, decimal target, bool fires)
    {
        var (executor, _, _, _) = await Run(Fixtures.Trigger(TriggerAction.Bank, "SessionStats.Bets", comparison, target, 1m));
        Assert.Equal(fires, executor.Calls.Count == 1);
    }

    [Fact]
    public async Task SiteStatsProperties_CanTrigger()
    {
        var (executor, _, _, _) = await Run(Fixtures.Trigger(TriggerAction.Bank, "SiteStats.Balance", TriggerComparison.LargerOrEqualTo, 100m, 1m));
        Assert.Single(executor.Calls);
    }

    [Fact]
    public async Task ResetAndStopTriggers_RespectApplyFlags()
    {
        var settings = new InternalBetSettings();
        settings.Triggers.Add(AtBets(TriggerAction.Reset, 1));
        settings.Triggers.Add(AtBets(TriggerAction.Stop, 1));
        var context = Context(new FakeExecutor(), new StubStrategy(), settings);
        context.ApplyResetConditions = false;
        context.ApplyStopConditions = false;
        context.Counted(DiceBet(true));
        var state = new BetProcessingState();

        await BettingPipeline.RunBetTriggersAsync(context, new BetDecision(), state);

        Assert.False(state.Reset);
        Assert.Null(state.StopReason);
    }
}

public class NotificationStepTests
{
    [Fact]
    public async Task FiringNotifications_AreRaised()
    {
        var context = Context(new FakeExecutor(), new StubStrategy());
        var raised = new List<Trigger>();
        Trigger fires = AtBets(TriggerAction.Popup, 1);
        Trigger waits = AtBets(TriggerAction.Popup, 2);
        Trigger disabled = AtBets(TriggerAction.Popup, 1);
        disabled.Enabled = false;
        context.NotificationTriggers = new[] { fires, waits, disabled };
        context.OnNotification = t => { raised.Add(t); return Task.CompletedTask; };
        context.Counted(DiceBet(true));

        await BettingPipeline.RunNotificationTriggersAsync(context);

        Assert.Same(fires, Assert.Single(raised));
    }

    [Fact]
    public async Task WithoutAHandler_NothingHappens()
    {
        var context = Context(new FakeExecutor(), new StubStrategy());
        context.NotificationTriggers = new[] { AtBets(TriggerAction.Popup, 0) };
        await BettingPipeline.RunNotificationTriggersAsync(context);
    }
}

public class AutomaticActionTests
{
    [Fact]
    public async Task UpperBalanceLimit_Withdraws()
    {
        var executor = new FakeExecutor();
        executor.SiteStats.Balance = 200m;
        var settings = new InternalBetSettings
        {
            EnableUpperLimit = true, UpperLimitCompare = "Balance", UpperLimitAction = LimitAction.Withdraw,
            UpperLimit = 150m, UpperLimitActionAmount = 25m, UpperLimitAddress = "vault",
        };
        var context = Context(executor, new StubStrategy(), settings);
        var decision = new BetDecision();

        await BettingPipeline.RunAutomaticActionsAsync(context, context.Counted(DiceBet(true)), decision);

        Assert.Equal("Withdraw vault 25", Assert.Single(executor.Calls));
        Assert.Equal(new BetAction(BetActionType.Withdraw, 25m, "vault", true), Assert.Single(decision.Actions));
    }

    [Fact]
    public async Task UpperBalanceLimit_Banks()
    {
        var executor = new FakeExecutor();
        executor.SiteStats.Balance = 200m;
        var settings = new InternalBetSettings
        {
            EnableUpperLimit = true, UpperLimitCompare = "Balance", UpperLimitAction = LimitAction.Bank,
            UpperLimit = 150m, UpperLimitActionAmount = 10m,
        };
        var context = Context(executor, new StubStrategy(), settings);

        await BettingPipeline.RunAutomaticActionsAsync(context, context.Counted(DiceBet(true)), new BetDecision());

        Assert.Equal("Bank 10", Assert.Single(executor.Calls));
    }

    [Fact]
    public async Task ResetSeedEveryTwoBets()
    {
        var executor = new FakeExecutor();
        var context = Context(executor, new StubStrategy(), new InternalBetSettings { EnableResetSeedBets = true, ResetSeedBets = 2 });

        await BettingPipeline.RunAutomaticActionsAsync(context, context.Counted(DiceBet(true)), new BetDecision());
        Assert.Empty(executor.Calls);
        await BettingPipeline.RunAutomaticActionsAsync(context, context.Counted(DiceBet(true)), new BetDecision());
        Assert.Equal("ResetSeed", Assert.Single(executor.Calls));
    }

    [Fact]
    public async Task ResetSeedEachTimeTheProfitGrowsByTheAmount()
    {
        var executor = new FakeExecutor();
        var bet = DiceBet(true);
        var context = Context(executor, new StubStrategy(), new InternalBetSettings { EnableResetSeedProfit = true, ResetSeedProfit = bet.Profit * 1.5m });

        await BettingPipeline.RunAutomaticActionsAsync(context, context.Counted(bet), new BetDecision());
        Assert.Empty(executor.Calls);
        await BettingPipeline.RunAutomaticActionsAsync(context, context.Counted(DiceBet(true)), new BetDecision());
        Assert.Equal("ResetSeed", Assert.Single(executor.Calls));
        await BettingPipeline.RunAutomaticActionsAsync(context, context.Counted(DiceBet(true)), new BetDecision());
        Assert.Single(executor.Calls);
    }

    [Fact]
    public async Task NothingEnabled_NothingHappens()
    {
        var executor = new FakeExecutor();
        var context = Context(executor, new StubStrategy());
        var decision = new BetDecision();
        await BettingPipeline.RunAutomaticActionsAsync(context, context.Counted(DiceBet(true)), decision);
        Assert.Empty(executor.Calls);
        Assert.Empty(decision.Actions);
    }
}

public class ChooseNextBetTests
{
    [Fact]
    public void NoReset_AsksTheStrategyForItsNextBet()
    {
        var strategy = new StubStrategy();
        var expected = new PlaceDiceBet(7m, false, 20m);
        Bet? seen = null;
        strategy.Next = (bet, win) => { seen = bet; return expected; };
        var context = Context(new FakeExecutor(), strategy);
        Bet bet = DiceBet(true);
        var decision = new BetDecision();

        Assert.Same(expected, BettingPipeline.ChooseNextBet(context, bet, reset: false, decision));
        Assert.Same(bet, seen);
        Assert.Equal(0, strategy.ResetCalls);
        Assert.False(decision.WasReset);
        Assert.Empty(decision.Actions);
    }

    [Theory]
    [DecimalData(Games.Dice, typeof(PlaceDiceBet))]
    [DecimalData(Games.Limbo, typeof(PlaceLimboBet))]
    [DecimalData(Games.Twist, typeof(PlaceTwistBet))]
    public void Reset_UsesTheStrategysResetForTheCurrentGame(Games game, Type expected)
    {
        var strategy = new StubStrategy();
        var context = Context(new FakeExecutor(), strategy, game: game);
        var decision = new BetDecision();

        PlaceBet? next = BettingPipeline.ChooseNextBet(context, DiceBet(false), reset: true, decision);

        Assert.IsType(expected, next);
        Assert.Equal(0, strategy.NextCalls);
        Assert.True(decision.WasReset);
        Assert.Equal(BetActionType.Reset, Assert.Single(decision.Actions).Type);
    }
}

public class PrepareFirstBetTests
{
    [Fact]
    public void UsesTheStrategysStartingBet_WithLimits()
    {
        var strategy = new StubStrategy { Reset = g => new PlaceDiceBet(10m, true, 49.5m) };
        var context = Context(new FakeExecutor(), strategy, new InternalBetSettings { EnableMaxBet = true, MaxBet = 3m });

        PlaceBet? first = BettingPipeline.PrepareFirstBet(context);

        Assert.Equal(3m, first!.Amount);
        Assert.Equal(1, strategy.ResetCalls);
    }

    [Fact]
    public void NoStartingBet_ReturnsNull()
    {
        var context = Context(new FakeExecutor(), new StubStrategy { Reset = g => null });
        Assert.Null(BettingPipeline.PrepareFirstBet(context));
    }
}
