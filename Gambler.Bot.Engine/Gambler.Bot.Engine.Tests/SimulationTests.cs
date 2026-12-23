using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Common.Interfaces;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Engine;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Collections.Generic;
using System.Threading;
using Xunit;

namespace Gambler.Bot.Engine.Tests;

public class FakeProvablyFair : IProvablyFair
{
    public int CallCount = 0;
    public IGameResult GetLucky(string ServerSeed, string ClientSeed, int Nonce, Games Game)
    {
        CallCount++;
        if (Game == Games.Dice)
            return new DiceResult { Roll = 49.50m + (Nonce % 10) / 100m };
        if (Game == Games.Limbo)
            return new LimboResult { Result = 1.5m + (Nonce % 10) / 10m };
        throw new NotSupportedException(Game.ToString());
    }

    public string GetHash(string ServerSeed) => "hash-" + ServerSeed.Length;

    public string GenerateNewClientSeed() => "clientseed1234567890";

    public GRandom Random { get; } = new GRandom();
}

public class FailingStrategy : BaseStrategy
{
    public FailingStrategy() : base(NullLogger.Instance) { }
    public FailingStrategy(NullLogger logger) : base(logger) { }
    public override string StrategyName { get; protected set; } = "FailingStrategy";
    protected override PlaceBet NextBet(Bet PreviousBet, bool Win) => throw new InvalidOperationException("script failed");
    public override PlaceBet RunReset(Games game) => null;
}

public class SimulationTests
{
    [Fact]
    public void Simulation_RunsBets()
    {
        var fake = new FakeProvablyFair();
        var site = new SiteDetails
        {
            name = "FakeSite",
            edge = 1,
            maxroll = 99,
            NonceBased = true,
            Currencies = new[] { "BTC" },
            Games = new[] { "Dice" },
            GameSettings = new Dictionary<string, IGameConfig>
            {
                ["Dice"] = new DiceConfig { Edge = 1, MaxRoll = 99 }
            }
        };
        BaseStrategy strategy = new Martingale(NullLogger.Instance);
        var sim = new Simulation(NullLogger.Instance);
        using var done = new ManualResetEventSlim(false);
        sim.OnSimulationComplete += (s, e) => done.Set();

        sim.Initialize(100m, 1000, fake, site, strategy, new InternalBetSettings(), "tmp", true);
        sim.Start(Games.Dice);

        bool finished = done.Wait(TimeSpan.FromSeconds(20));
        Assert.True(finished, "simulation did not complete within 20s");
        Assert.Null(sim.Error);
        Assert.True(sim.TotalBetsPlaced > 0, "no bets were placed (TotalBetsPlaced=0), GetLucky calls=" + fake.CallCount);
        Assert.Equal(1000, sim.TotalBetsPlaced);
    }

    [Fact]
    public void Simulation_IgnoresTheRunTimeLimit()
    {
        // simulated bets take no real time, so the limit would end a long simulation early
        var sim = new Simulation(NullLogger.Instance);
        using var done = new ManualResetEventSlim(false);
        sim.OnSimulationComplete += (s, e) => done.Set();

        sim.Initialize(100m, 10, new FakeProvablyFair(), Fixtures.Site(), new Martingale(NullLogger.Instance) { MinBet = 0.0001m }, new InternalBetSettings { EnableStopAfterTime = true, StopAfterTime = 0 }, "tmp", false);
        sim.Start(Games.Dice);

        Assert.True(done.Wait(TimeSpan.FromSeconds(20)));
        Assert.Equal(10, sim.TotalBetsPlaced);
    }

    [Fact]
    public void Simulation_Limbo_RunsBets()
    {
        var fake = new FakeProvablyFair();
        var site = new SiteDetails
        {
            name = "FakeSite",
            edge = 1,
            NonceBased = true,
            Currencies = new[] { "BTC" },
            Games = new[] { "Limbo" },
            GameSettings = new Dictionary<string, IGameConfig>
            {
                ["Limbo"] = new LimboConfig { Edge = 1, MaxPayout = 1000 }
            }
        };
        BaseStrategy strategy = new Martingale(NullLogger.Instance);
        strategy.Config = new LimboConfig { Edge = 1, MaxPayout = 1000 };
        var sim = new Simulation(NullLogger.Instance);
        using var done = new ManualResetEventSlim(false);
        Exception? captured = null;
        sim.OnSimulationComplete += (s, e) => done.Set();
        sim.OnSimulationError += (s, e) => captured = e;

        sim.Initialize(100m, 100, fake, site, strategy, new InternalBetSettings(), "tmp", false);
        sim.Start(Games.Limbo);

        bool finished = done.Wait(TimeSpan.FromSeconds(20));
        Assert.True(finished, "simulation did not complete within 20s");
        Assert.True(captured == null, "simulation raised an error: " + captured);
        Assert.True(sim.TotalBetsPlaced > 0, "no bets were placed (TotalBetsPlaced=0), GetLucky calls=" + fake.CallCount);
        Assert.Equal(100, sim.TotalBetsPlaced);
    }

    [Fact]
    public void Simulation_SurfacesStrategyError()
    {
        var fake = new FakeProvablyFair();
        var site = new SiteDetails
        {
            name = "FakeSite",
            edge = 1,
            NonceBased = true,
            Currencies = new[] { "BTC" },
            Games = new[] { "Dice" },
            GameSettings = new Dictionary<string, IGameConfig>
            {
                ["Dice"] = new DiceConfig { Edge = 1, MaxRoll = 99 }
            }
        };
        BaseStrategy strategy = new FailingStrategy();
        var sim = new Simulation(NullLogger.Instance);
        using var done = new ManualResetEventSlim(false);
        Exception? captured = null;
        sim.OnSimulationComplete += (s, e) => done.Set();
        sim.OnSimulationError += (s, e) => captured = e;

        sim.Initialize(100m, 100, fake, site, strategy, new InternalBetSettings(), "tmp", false);
        sim.Start(Games.Dice);

        bool finished = done.Wait(TimeSpan.FromSeconds(20));
        Assert.True(finished, "simulation did not complete within 20s");
        Assert.NotNull(captured);
        Assert.NotNull(sim.Error);
    }
}
