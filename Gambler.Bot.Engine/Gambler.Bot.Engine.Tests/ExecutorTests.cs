using Gambler.Bot.Common.Enums;
using Gambler.Bot.Engine.Executors;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.RangeDice;
using Gambler.Bot.Common.Games.Twist;
using static Gambler.Bot.Engine.Tests.Fixtures;

namespace Gambler.Bot.Engine.Tests;

public class SimulatedBetsTests
{
    [Theory]
    [DecimalData(Games.Dice, true)]
    [DecimalData(Games.Twist, true)]
    [DecimalData(Games.Limbo, true)]
    [DecimalData(Games.Crash, false)]
    [DecimalData(Games.RangeDice, false)]
    public void Supports(Games game, bool supported) => Assert.Equal(supported, SimulatedBets.Supports(game));

    [Theory]
    [DecimalData(49.5, 1, 1)]        // 99/49.5 = 2x: profit 1
    [DecimalData(9.9, 1, 9)]         // 10x: profit 9
    [DecimalData(49.5, 0.5, 0.5)]
    public void DiceProfit_OnAWin_UsesTheEdge(decimal chance, decimal amount, decimal expected)
        => Assert.Equal(expected, SimulatedBets.Profit(new PlaceDiceBet(amount, true, chance), true, Dice));

    [Fact]
    public void Loss_CostsTheStake()
    {
        Assert.Equal(-3m, SimulatedBets.Profit(new PlaceDiceBet(3m, true, 49.5m), false, Dice));
        Assert.Equal(-3m, SimulatedBets.Profit(new PlaceLimboBet(3m, 5m), false, Limbo));
        Assert.Equal(-3m, SimulatedBets.Profit(new PlaceTwistBet(3m, true, 20m), false, Twist));
    }

    [Fact]
    public void LimboProfit_IsPayoutTimesStake()
        => Assert.Equal(4m, SimulatedBets.Profit(new PlaceLimboBet(2m, 3m), true, Limbo));

    [Fact]
    public void TwistProfit_UsesTheEdge()
        => Assert.Equal(1m, SimulatedBets.Profit(new PlaceTwistBet(1m, true, 49.5m), true, Twist));

    [Fact]
    public void UnsupportedGame_Throws()
    {
        var range = new PlaceRangeDiceBet(RangeDiceType.In, 1m, 10, 20);
        Assert.Throws<NotSupportedException>(() => SimulatedBets.Profit(range, true, Dice));
        Assert.Throws<NotSupportedException>(() => SimulatedBets.Forced(range, true, Dice));
    }

    [Theory]
    [DecimalData(true, true)]
    [DecimalData(true, false)]
    [DecimalData(false, true)]
    [DecimalData(false, false)]
    [DecimalData(true, true, 95)]
    [DecimalData(false, false, 2)]
    public void ForcedDice_RollMatchesTheOutcome(bool high, bool win, double chance = 49.5)
    {
        var bet = (DiceBet)SimulatedBets.Forced(new PlaceDiceBet(1m, high, (decimal)chance), win, Dice);
        Assert.Equal(win, bet.IsWin);
        Assert.Equal(win, bet.GetWin(Dice));
        Assert.InRange(bet.Roll, 0m, Dice.MaxRoll);
    }

    [Theory]
    [DecimalData(true, true)]
    [DecimalData(false, false)]
    [DecimalData(true, false)]
    public void ForcedTwist_RollMatchesTheOutcome(bool high, bool win)
    {
        var bet = (TwistBet)SimulatedBets.Forced(new PlaceTwistBet(1m, high, 30m), win, Twist);
        Assert.Equal(win, bet.GetWin(Twist));
    }

    [Theory]
    [DecimalData(true, 2)]
    [DecimalData(false, 2)]
    [DecimalData(false, 1.01)]
    public void ForcedLimbo_ResultMatchesTheOutcome(bool win, double payout)
    {
        var bet = (LimboBet)SimulatedBets.Forced(new PlaceLimboBet(1m, (decimal)payout), win, Limbo);
        Assert.Equal(win, bet.GetWin(Limbo));
    }

    [Fact]
    public void FromResult_CopiesTheBetAndSeeds()
    {
        var bet = (DiceBet)SimulatedBets.FromResult(new PlaceDiceBet(2m, false, 30m), new DiceResult { Roll = 10m }, Dice, "server", "hash", "client", 7);

        Assert.Equal(2m, bet.TotalAmount);
        Assert.Equal(30m, bet.Chance);
        Assert.False(bet.High);
        Assert.Equal(10m, bet.Roll);
        Assert.Equal(7, bet.Nonce);
        Assert.Equal("server", bet.ServerSeed);
        Assert.Equal("hash", bet.ServerHash);
        Assert.Equal("client", bet.ClientSeed);
        Assert.True(bet.IsWin);
        Assert.Equal(SimulatedBets.Profit(new PlaceDiceBet(2m, false, 30m), true, Dice), bet.Profit);
    }

    [Fact]
    public void FromResult_WrongResultTypeForTheGame_Throws()
        => Assert.Throws<InvalidOperationException>(() =>
            SimulatedBets.FromResult(new PlaceDiceBet(1m, true, 49.5m), new LimboResult { Result = 2m }, Dice, "s", "h", "c", 0));
}

public class ScriptedOutcomeExecutorTests
{
    [Fact]
    public async Task PlaysTheOutcomesInOrder_AndKeepsSiteStats()
    {
        var executor = new ScriptedOutcomeExecutor(new[] { true, false, true }, Site(), 10m);

        Bet first = (await executor.PlaceBetAsync(new PlaceDiceBet(1m, true, 49.5m)))!;
        Bet second = (await executor.PlaceBetAsync(new PlaceDiceBet(2m, true, 49.5m)))!;

        Assert.True(first.IsWin);
        Assert.False(second.IsWin);
        Assert.Equal(2, executor.Used);
        Assert.Equal(10m + 1m - 2m, executor.Balance);
        Assert.Equal(-1m, executor.SiteStats.Profit);
        Assert.Equal(3m, executor.SiteStats.Wagered);
        Assert.Equal(2, executor.SiteStats.Bets);
        Assert.Equal(1, executor.SiteStats.Wins);
        Assert.Equal(1, executor.SiteStats.Losses);
    }

    [Fact]
    public async Task AllowsANegativeBalance()
    {
        var executor = new ScriptedOutcomeExecutor(new[] { false }, Site(), 1m);
        Bet? bet = await executor.PlaceBetAsync(new PlaceDiceBet(5m, true, 49.5m));
        Assert.NotNull(bet);
        Assert.Equal(-4m, executor.Balance);
    }

    [Fact]
    public async Task SiteActions_SpendTheBalance()
    {
        var executor = new ScriptedOutcomeExecutor(Array.Empty<bool>(), Site(), 100m);
        Assert.True(await executor.WithdrawAsync("a", 10m));
        Assert.True(await executor.BankAsync(5m));
        Assert.True(await executor.InvestAsync(3m));
        Assert.True(await executor.TipAsync("b", 2m));
        Assert.True(await executor.ResetSeedAsync());
        Assert.Equal(80m, executor.Balance);
    }

    [Fact]
    public async Task UnknownGame_Throws()
    {
        var site = Site();
        site.GameSettings.Remove("Limbo");
        var executor = new ScriptedOutcomeExecutor(new[] { true }, site, 10m);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await executor.PlaceBetAsync(new PlaceLimboBet(1m, 2m)));
    }

    [Fact]
    public async Task NullBet_Throws()
    {
        var executor = new ScriptedOutcomeExecutor(new[] { true }, Site(), 10m);
        await Assert.ThrowsAsync<ArgumentNullException>(async () => await executor.PlaceBetAsync(null!));
    }

    [Fact]
    public void IsNeverBusy() => Assert.False(new ScriptedOutcomeExecutor(new[] { true }, Site(), 1m).IsBusy);
}

public class SimulatedExecutorTests
{
    static SimulatedExecutor Executor(decimal balance = 100m, bool nonceBased = true, FakeProvablyFair? fair = null)
        => new(fair ?? new FakeProvablyFair(), Site(nonceBased), balance);

    [Fact]
    public async Task RefusesABetLargerThanTheBalance()
    {
        var executor = Executor(balance: 1m);
        Bet? bet = await executor.PlaceBetAsync(new PlaceDiceBet(2m, true, 49.5m));
        Assert.Null(bet);
        Assert.Equal(new BetFailure(ErrorType.BalanceTooLow, "Balance too low for the next bet."), executor.LastFailure);
        Assert.Equal(1m, executor.Balance);
        Assert.Equal(0, executor.SiteStats.Bets);
    }

    [Fact]
    public async Task NonceBasedSite_KeepsTheSeeds_AndCountsTheNonce()
    {
        var executor = Executor();
        var first = (DiceBet)(await executor.PlaceBetAsync(new PlaceDiceBet(1m, true, 49.5m)))!;
        string? seed = executor.ServerSeed;
        var second = (DiceBet)(await executor.PlaceBetAsync(new PlaceDiceBet(1m, true, 49.5m)))!;

        Assert.Equal(0, first.Nonce);
        Assert.Equal(1, second.Nonce);
        Assert.Equal(seed, executor.ServerSeed);
        Assert.Equal(2, executor.Nonce);
        Assert.Equal(64, seed!.Length);
    }

    [Fact]
    public async Task NotNonceBasedSite_NewSeedsEveryBet()
    {
        var executor = Executor(nonceBased: false);
        var first = (DiceBet)(await executor.PlaceBetAsync(new PlaceDiceBet(1m, true, 49.5m)))!;
        var second = (DiceBet)(await executor.PlaceBetAsync(new PlaceDiceBet(1m, true, 49.5m)))!;
        Assert.Equal(0, first.Nonce);
        Assert.Equal(0, second.Nonce);
    }

    [Fact]
    public async Task ResetSeed_StartsTheNonceAgain()
    {
        var executor = Executor();
        await executor.PlaceBetAsync(new PlaceDiceBet(1m, true, 49.5m));
        await executor.PlaceBetAsync(new PlaceDiceBet(1m, true, 49.5m));

        Assert.True(await executor.ResetSeedAsync());
        Assert.Equal(0, executor.Nonce);
    }

    [Fact]
    public async Task UsesTheProvablyFairResult()
    {
        var fair = new FakeProvablyFair();
        var executor = Executor(fair: fair);
        // FakeProvablyFair rolls 49.50 at nonce 0: a low bet under 49.5 loses, a high bet over 50.49 loses
        var bet = (DiceBet)(await executor.PlaceBetAsync(new PlaceDiceBet(1m, false, 60m)))!;

        Assert.Equal(49.50m, bet.Roll);
        Assert.True(bet.IsWin);
        Assert.Equal(1, fair.CallCount);
        Assert.Equal(executor.ServerSeedHash, bet.ServerHash);
    }

    [Fact]
    public async Task RaisesBetResolved()
    {
        var executor = Executor();
        Bet? raised = null;
        executor.BetResolved += (s, b) => raised = b;
        Bet bet = (await executor.PlaceBetAsync(new PlaceDiceBet(1m, true, 49.5m)))!;
        Assert.Same(bet, raised);
    }

    [Fact]
    public void GenerateSeeds_SetsAllThree()
    {
        var executor = Executor();
        executor.GenerateSeeds();
        Assert.Equal(64, executor.ServerSeed!.Length);
        Assert.Equal("hash-64", executor.ServerSeedHash);
        Assert.Equal("clientseed1234567890", executor.ClientSeed);
    }

    [Fact]
    public async Task SpendingMoreThanTheBalance_Fails()
    {
        var executor = Executor(balance: 10m);
        Assert.False(await executor.WithdrawAsync("a", 11m));
        Assert.Equal(10m, executor.Balance);
        Assert.True(await executor.WithdrawAsync("a", 10m));
        Assert.Equal(0m, executor.Balance);
    }
}
