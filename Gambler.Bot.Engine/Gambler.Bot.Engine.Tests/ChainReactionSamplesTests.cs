using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Common.Interfaces;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.ChainReactionModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gambler.Bot.Engine.Tests;

/// <summary>Every ready-made Chain Reaction rule list runs in the simulator.</summary>
public class ChainReactionSamplesTests
{
    /// <summary>A fixed row of random results, so the tests do the same every time.</summary>
    sealed class RepeatableResults : IProvablyFair
    {
        readonly Random _random = new(3);

        public IGameResult GetLucky(string serverSeed, string clientSeed, int nonce, Games game) => game switch
        {
            Games.Dice => new DiceResult { Roll = _random.Next(10000) / 100m },
            _ => throw new NotSupportedException(game.ToString())
        };

        public string GetHash(string serverSeed) => "hash";
        public string GenerateNewClientSeed() => "clientseed";
        public GRandom Random { get; } = new();
    }

    const decimal Start = 0.00000100m;

    static (Simulation Simulation, List<Bet> Bets) Simulate(ReactionSample sample)
    {
        var dice = new DiceConfig { Edge = 1, MaxRoll = 99.99m };
        var site = new SiteDetails
        {
            name = "FakeSite",
            edge = 1,
            maxroll = 99.99m,
            NonceBased = true,
            Currencies = new[] { "BTC" },
            Games = new[] { "Dice" },
            GameSettings = new Dictionary<string, IGameConfig> { ["Dice"] = dice },
        };
        var strategy = new ChainReaction { StartAmount = Start, StartChance = 49.5m, Rules = ReactionSamples.Create(sample, Start) };
        strategy.Config = dice;
        var simulation = new Simulation(NullLogger.Instance);
        var bets = new List<Bet>();
        using var done = new ManualResetEventSlim(false);
        simulation.OnBetSimulated += (_, e) => bets.Add(e.NewBet);
        simulation.OnSimulationComplete += (_, _) => done.Set();
        simulation.Initialize(1m, 2000, new RepeatableResults(), site, strategy, new InternalBetSettings(), "tmp", false);
        simulation.Start(Games.Dice);
        Assert.True(done.Wait(TimeSpan.FromSeconds(30)), "the simulation did not finish");
        return (simulation, bets);
    }

    public static TheoryData<ReactionSample> Samples => new(Enum.GetValues<ReactionSample>());

    [Theory]
    [MemberData(nameof(Samples))]
    public void EverySample_Runs(ReactionSample sample)
    {
        var (simulation, bets) = Simulate(sample);

        Assert.Null(simulation.Error);
        // all bets, unless the sample's own loss limit stopped it
        if (bets.Count < 2000)
        {
            Assert.Contains("Chain Reaction rule: Loss", simulation.EndReason);
            Assert.True(simulation.Profit <= -200 * Start);
        }
        Assert.True(bets.Count > 20);
        Assert.Equal(Start, bets[0].TotalAmount);
        Assert.All(bets, b => Assert.True(b.TotalAmount >= Start));
        Assert.True(bets.Select(b => b.TotalAmount).Distinct().Count() > 2);
    }

    [Fact]
    public void Martingale_NeverDoublesPastItsCap()
    {
        Assert.Equal(64 * Start, Simulate(ReactionSample.MartingaleWithLossCap).Bets.Max(b => b.TotalAmount));
    }

    [Fact]
    public void Paroli_BetsOneTwoFour()
    {
        Assert.Equal(new[] { Start, 2 * Start, 4 * Start }, Simulate(ReactionSample.Paroli).Bets.Select(b => b.TotalAmount).Distinct().Order());
    }

    [Fact]
    public void DAlembert_MovesOneStepAtATime()
    {
        var bets = Simulate(ReactionSample.DAlembert).Bets;

        for (int i = 1; i < bets.Count; i++)
            Assert.Equal(bets[i - 1].IsWin ? Math.Max(Start, bets[i - 1].TotalAmount - Start) : bets[i - 1].TotalAmount + Start, bets[i].TotalAmount);
    }

    [Fact]
    public void TargetAndRestart_GoesBackToTheStartingBet_AtTheTarget()
    {
        var bets = Simulate(ReactionSample.TargetAndRestart).Bets;
        decimal round = 0;
        int targets = 0;
        for (int i = 0; i < bets.Count - 1; i++)
        {
            round += bets[i].Profit;
            if (round < 10 * Start)
                continue;
            targets++;
            round = 0;
            Assert.Equal(Start, bets[i + 1].TotalAmount);
        }
        Assert.True(targets > 0);
    }
}
