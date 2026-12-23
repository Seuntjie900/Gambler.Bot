using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;

namespace Gambler.Bot.Engine.Tests;

/// <summary>Starting settings changed while a session runs are used without stopping it.</summary>
public class LiveSettingsTests
{
    /// <summary>Runs the outcomes, calling <paramref name="change"/> while bet number <paramref name="during"/> is placed.</summary>
    static async Task<PlaceDiceBet[]> Run(BaseStrategy strategy, int during, Action change, params bool?[] outcomes)
    {
        var executor = new FakeExecutor(outcomes);
        int placed = 0;
        executor.OnPlacing = _ => { if (++placed == during) change(); };
        var context = new BettingContext(executor, strategy, new InternalBetSettings(), new SessionStats(true), Games.Dice) { TrackBettingSpeed = false };
        await new BettingSession(context).RunAsync(outcomes.Length);
        return executor.Placed.Cast<PlaceDiceBet>().ToArray();
    }

    static Martingale Martingale() => new() { MinBet = 1, BaseChance = 50, starthigh = true };

    [Fact]
    public async Task Martingale_WinningStreak_UsesNewAmountChanceAndSide_OnTheNextBet()
    {
        var s = Martingale();
        var bets = await Run(s, 2, () => { s.MinBet = 5; s.BaseChance = 40; s.starthigh = false; }, true, true, true, true);

        Assert.Equal(new[] { 1m, 1m, 5m, 5m }, bets.Select(b => b.Amount));
        Assert.Equal(new[] { 50m, 50m, 40m, 40m }, bets.Select(b => b.Chance));
        Assert.Equal(new[] { true, true, false, false }, bets.Select(b => b.High));
    }

    [Fact]
    public async Task Martingale_LosingStreak_KeepsItsAmounts_ButUsesTheNewChance()
    {
        var s = Martingale();
        var bets = await Run(s, 2, () => { s.MinBet = 5; s.BaseChance = 40; }, false, false, false, true, true);

        Assert.Equal(new[] { 1m, 2m, 4m, 8m, 5m }, bets.Select(b => b.Amount));
        Assert.Equal(new[] { 50m, 50m, 40m, 40m, 40m }, bets.Select(b => b.Chance));
    }

    [Fact]
    public async Task Martingale_UsesTheNewMultiplier()
    {
        var s = Martingale();
        var bets = await Run(s, 2, () => s.BaseMultiplier = 3, false, false, false);

        Assert.Equal(new[] { 1m, 2m, 6m }, bets.Select(b => b.Amount));
    }

    [Fact]
    public async Task Martingale_ChanceSetByAStreakRule_IsKeptUntilTheRuleIsDone()
    {
        var s = Martingale();
        s.EnableChangeChanceWin = true;
        s.ChangeChanceWinStreak = 2;
        s.ChangeChanceWinTo = 80;
        var bets = await Run(s, 3, () => s.BaseChance = 40, true, true, true, false, true, true);

        Assert.Equal(new[] { 50m, 50m, 80m, 80m, 80m, 40m }, bets.Select(b => b.Chance));
    }

    public static TheoryData<BaseStrategy, Action<BaseStrategy>> RepeatingStrategies => new()
    {
        { new DAlembert { MinBet = 1, Chance = 50 }, s => ((DAlembert)s).Chance = 40 },
        { new Fibonacci { minbet = 1, Chance = 50, EnableFiboLevel = false }, s => ((Fibonacci)s).Chance = 40 },
        { new Labouchere { BetList = { 1, 2, 3 }, Chance = 50 }, s => ((Labouchere)s).Chance = 40 },
        { new Labouchere { BetList = { 1, 2 }, Chance = 50 }, s => ((Labouchere)s).Chance = 40 }, // list runs out
        { new ChainReaction { StartAmount = 1, StartChance = 50 }, s => ((ChainReaction)s).StartChance = 40 },
    };

    [Theory]
    [MemberData(nameof(RepeatingStrategies))]
    public async Task OtherStrategies_UseTheNewChance_OnTheNextBet(BaseStrategy strategy, Action<BaseStrategy> change)
    {
        var bets = await Run(strategy, 1, () => change(strategy), true, false, true);

        Assert.Equal(new[] { 50m, 40m, 40m }, bets.Select(b => b.Chance));
    }

    [Fact]
    public async Task Labouchere_And_ChainReaction_UseTheNewSide()
    {
        var lab = new Labouchere { BetList = { 1, 2, 3 }, Chance = 50 };
        var chain = new ChainReaction { StartAmount = 1 };

        Assert.False((await Run(lab, 1, () => lab.starthigh = false, false, false))[1].High);
        Assert.False((await Run(chain, 1, () => chain.StartHigh = false, false, false))[1].High);
    }
}
