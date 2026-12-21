using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Engine.Executors;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gambler.Bot.Engine.Tests;

public class PipelineTests
{
    static SiteDetails Site(bool nonceBased = true) => new SiteDetails
    {
        name = "FakeSite",
        edge = 1,
        maxroll = 99,
        NonceBased = nonceBased,
        Currencies = new[] { "BTC" },
        Games = new[] { "Dice", "Limbo" },
        GameSettings = new Dictionary<string, IGameConfig>
        {
            ["Dice"] = new DiceConfig { Edge = 1, MaxRoll = 99 },
            ["Limbo"] = new LimboConfig { Edge = 1, MaxPayout = 1000 },
        }
    };

    static Martingale Martingale(decimal minBet = 1m, IGameConfig? config = null)
        => new Martingale(NullLogger.Instance) { MinBet = minBet, Config = config ?? new DiceConfig { Edge = 1, MaxRoll = 99 } };

    static Trigger StopAtBets(int bets) => new Trigger
    {
        Enabled = true,
        Action = TriggerAction.Stop,
        TriggerProperty = "SessionStats.Bets",
        TargetType = CompareAgainst.Value,
        Target = bets.ToString(),
        Comparison = TriggerComparison.Equals,
    };

    static (Simulation sim, decimal profitSeen, Exception? error) RunSimulation(BaseStrategy strategy, InternalBetSettings settings, Games game, long bets, decimal balance = 1_000_000m)
    {
        var sim = new Simulation(NullLogger.Instance);
        using var done = new ManualResetEventSlim(false);
        Exception? error = null;
        decimal profit = 0;
        sim.OnBetSimulated += (s, e) => profit += e.NewBet.Profit;
        sim.OnSimulationError += (s, e) => error = e;
        sim.OnSimulationComplete += (s, e) => done.Set();
        sim.Initialize(balance, bets, new FakeProvablyFair(), Site(), strategy, settings, Path.Combine(Path.GetTempPath(), "gbtest"), false);
        sim.Start(game);
        Assert.True(done.Wait(TimeSpan.FromSeconds(30)), "simulation did not finish");
        return (sim, profit, error);
    }

    [Fact]
    public void Simulation_LimboWithResetCondition_DoesNotCrash()
    {
        // the old simulator cast every reset bet to PlaceDiceBet, so Limbo/Twist resets became null
        var settings = new InternalBetSettings { EnableResetAfterBets = true, ResetAfterBets = 3 };
        var (sim, _, error) = RunSimulation(Martingale(config: Site().GameSettings["Limbo"]), settings, Games.Limbo, 50);

        Assert.Null(error);
        Assert.Equal(50, sim.TotalBetsPlaced);
    }

    [Fact]
    public void Simulation_AppliesBetSettingTriggers()
    {
        // the old simulator ignored bet-setting triggers entirely
        var settings = new InternalBetSettings();
        settings.Triggers.Add(StopAtBets(10));
        var (sim, _, error) = RunSimulation(Martingale(), settings, Games.Dice, 100);

        Assert.Null(error);
        Assert.Equal(10, sim.TotalBetsPlaced);
        Assert.StartsWith("Stop trigger fired", sim.EndReason);
    }

    [Fact]
    public void Simulation_BalanceMatchesTheBetsItCounted()
    {
        // the old simulator placed one bet more than it counted, so the balance included an extra bet
        var (sim, profitSeen, error) = RunSimulation(Martingale(), new InternalBetSettings(), Games.Dice, 250, balance: 10_000m);

        Assert.Null(error);
        Assert.Equal(250, sim.TotalBetsPlaced);
        Assert.Equal(250, sim.Stats!.Bets);
        Assert.Equal(10_000m + profitSeen, sim.Balance);
        Assert.Equal(profitSeen, sim.Profit);
    }

    [Fact]
    public void Simulation_StopsWhenBalanceTooLow()
    {
        var (sim, _, error) = RunSimulation(Martingale(minBet: 10m), new InternalBetSettings(), Games.Dice, 1000, balance: 5m);

        Assert.Null(error);
        Assert.Equal(0, sim.TotalBetsPlaced);
        Assert.Equal("Balance too low for the next bet.", sim.EndReason);
    }

    [Fact]
    public void Simulation_DoesNotChangeTheLiveStrategyOrSettings()
    {
        var strategy = Martingale();
        var settings = new InternalBetSettings();
        RunSimulation(strategy, settings, Games.Dice, 100);

        Assert.Equal(0, strategy.Amount);
        Assert.Empty(settings.Triggers);
    }

    [Fact]
    public void MaxBet_AppliesToFirstAndResetBets()
    {
        // live betting used to skip the min/max limits for the first bet and for reset bets
        var settings = new InternalBetSettings
        {
            EnableMaxBet = true,
            MaxBet = 0.5m,
            EnableResetAfterBets = true,
            ResetAfterBets = 2,
        };
        var outcomes = Enumerable.Repeat(false, 12).ToArray();
        var results = StreakRunner.Run(outcomes, Site(), Martingale(minBet: 1m), settings, Games.Dice, 100m);

        Assert.All(results, r => Assert.True(r.Placed));
        Assert.All(results, r => Assert.Equal(0.5m, r.Amount));
    }

    [Fact]
    public void StreakRunner_MartingaleDoublesOnLosses_AndStopsOnCondition()
    {
        var settings = new InternalBetSettings { EnableStopAfterLosses = true, StopAfterLosses = 4 };
        bool[] outcomes = { false, false, false, false, true, true };
        var results = StreakRunner.Run(outcomes, Site(), Martingale(minBet: 1m), settings, Games.Dice, 100m);

        Assert.Equal(new[] { 1m, 2m, 4m, 8m }, results.Take(4).Select(r => r.Amount));
        Assert.Equal(-15m, results[3].CumulativeProfit);
        Assert.False(results[4].Placed);
        Assert.False(string.IsNullOrEmpty(results[4].Note));
        Assert.False(results[5].Placed);
    }

    [Fact]
    public void StreakRunner_KeepsStrategyConfig_ForLimbo()
    {
        // the streak table's strategy copy lost Config, which Limbo strategies need for their payout
        var limbo = Site().GameSettings["Limbo"];
        var results = StreakRunner.Run(new[] { true, false, true }, Site(), Martingale(config: limbo), new InternalBetSettings(), Games.Limbo, 100m);

        Assert.All(results, r => Assert.True(r.Placed));
        Assert.All(results, r => Assert.NotNull(r.Payout));
    }

    [Fact]
    public void StreakRunner_IgnoresStopConditions_WhenAskedTo()
    {
        var settings = new InternalBetSettings { EnableStopAfterLosses = true, StopAfterLosses = 1 };
        var results = StreakRunner.Run(new[] { false, false, false }, Site(), Martingale(), settings, Games.Dice, 100m, applyStopConditions: false);

        Assert.All(results, r => Assert.True(r.Placed));
    }

    [Fact]
    public async Task Pipeline_CarriesOutWithdrawTrigger_ThroughTheExecutor()
    {
        var settings = new InternalBetSettings();
        settings.Triggers.Add(new Trigger
        {
            Enabled = true,
            Action = TriggerAction.Withdraw,
            Destination = "address",
            TriggerProperty = "SessionStats.Bets",
            TargetType = CompareAgainst.Value,
            Target = "1",
            Comparison = TriggerComparison.Equals,
            ValueType = CompareAgainst.Value,
            ValueProperty = "SessionStats.Bets",
            ValueValue = 7m,
        });
        var executor = new ScriptedOutcomeExecutor(new[] { true }, Site(), 100m);
        var strategy = Martingale();
        var context = new BettingContext(executor, strategy, settings, new SessionStats(true), Games.Dice);
        strategy.OnNeedStats += (s, e) => context.Stats; // normally wired by BettingSession
        PlaceBet first = BettingPipeline.PrepareFirstBet(context)!;
        Bet bet = (await executor.PlaceBetAsync(first))!;

        BetDecision decision = await BettingPipeline.ProcessAsync(context, bet);

        Assert.False(decision.Stop);
        var withdraw = Assert.Single(decision.Actions);
        Assert.Equal(BetActionType.Withdraw, withdraw.Type);
        Assert.Equal(7m, withdraw.Amount);
        Assert.Equal(100m + bet.Profit - 7m, executor.Balance);
    }

    [Fact]
    public async Task Pipeline_StopsWithError_WhenStrategyReturnsNoBet()
    {
        var executor = new ScriptedOutcomeExecutor(new[] { false }, Site(), 100m);
        var context = new BettingContext(executor, new FailingStrategy(), new InternalBetSettings(), new SessionStats(true), Games.Dice);
        Bet bet = (await executor.PlaceBetAsync(new PlaceDiceBet(1m, true, 49.5m)))!;

        // FailingStrategy throws from NextBet; a strategy returning null must stop with an error instead
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await BettingPipeline.ProcessAsync(context, bet));
        context.Strategy = new NullStrategy();
        BetDecision decision = await BettingPipeline.ProcessAsync(context, bet);
        Assert.True(decision.Stop);
        Assert.True(decision.StopIsError);
        Assert.Equal(BettingPipeline.StrategyReturnedNoBet, decision.StopReason);
    }

    class NullStrategy : BaseStrategy
    {
        public override string StrategyName { get; protected set; } = "Null";
        protected override PlaceBet NextBet(Bet PreviousBet, bool Win) => null!;
        public override PlaceBet RunReset(Games game) => null!;
    }
}
