using Gambler.Bot.Strategies.Helpers;

namespace Gambler.Bot.Tests;

public class LossStreakCalculatorTests
{
    static LossStreakInput Input(decimal balance = 100, decimal baseBet = 1, decimal chance = 49.5m, decimal edge = 1, decimal increase = 100, int bets = 1000)
        => new(balance, baseBet, chance, edge, increase, bets);

    [Theory]
    // counted by hand from the 2^bets equally likely sequences
    [InlineData(1, 1, 1 / 2.0)]
    [InlineData(1, 3, 7 / 8.0)]
    [InlineData(2, 2, 1 / 4.0)]
    [InlineData(2, 3, 3 / 8.0)]
    [InlineData(2, 4, 8 / 16.0)]
    [InlineData(3, 4, 3 / 16.0)]
    [InlineData(3, 5, 8 / 32.0)]
    [InlineData(5, 4, 0)]
    public void ChanceOfStreak_FairCoin(int streak, int bets, double expected)
    {
        Assert.Equal(expected, LossStreakCalculator.ChanceOfStreak(0.5, streak, bets), 14);
    }

    [Theory]
    [InlineData(0.05)]
    [InlineData(0.505)]
    [InlineData(0.9)]
    public void ChanceOfStreak_MatchesEverySequenceListed(double lossChance)
    {
        for (int bets = 1; bets <= 12; bets++)
            for (int streak = 1; streak <= bets + 1; streak++)
                Assert.Equal(Enumerate(lossChance, streak, bets), LossStreakCalculator.ChanceOfStreak(lossChance, streak, bets), 12);
    }

    static double Enumerate(double lossChance, int streak, int bets)
    {
        double sum = 0;
        for (int sequence = 0; sequence < 1 << bets; sequence++)
        {
            double chance = 1;
            int run = 0;
            bool hit = false;
            for (int i = 0; i < bets; i++)
            {
                bool loss = (sequence >> i & 1) == 1;
                chance *= loss ? lossChance : 1 - lossChance;
                run = loss ? run + 1 : 0;
                hit |= run >= streak;
            }
            if (hit)
                sum += chance;
        }
        return sum;
    }

    [Theory]
    [InlineData(0.505, 10, 5000)]
    [InlineData(0.505, 20, 100000)]
    [InlineData(0.99, 400, 20000)]
    public void ChanceOfStreak_MatchesFollowingTheCurrentRun(double lossChance, int streak, int bets)
    {
        // a different way to the same number: the chance of each current run length after every bet
        var run = new double[streak];
        run[0] = 1;
        double hit = 0;
        for (int bet = 0; bet < bets; bet++)
        {
            double alive = run.Sum();
            hit += run[streak - 1] * lossChance;
            for (int i = streak - 1; i > 0; i--)
                run[i] = run[i - 1] * lossChance;
            run[0] = alive * (1 - lossChance);
        }

        Assert.Equal(hit, LossStreakCalculator.ChanceOfStreak(lossChance, streak, bets), 9);
    }

    [Fact]
    public void ChanceOfStreak_IsNotTheShortcut()
    {
        // 1000 * 0.5^5 would be over 31
        double chance = LossStreakCalculator.ChanceOfStreak(0.5, 5, 1000);

        Assert.InRange(chance, 0.9999, 1);
    }

    [Theory]
    [InlineData(0, 3, 10, 0)]
    [InlineData(1, 3, 10, 1)]
    [InlineData(1, 11, 10, 0)]
    [InlineData(0.5, 1, 0, 0)]
    [InlineData(0.000001, 1000000, 10000000, 0)]
    public void ChanceOfStreak_Limits(double lossChance, int streak, int bets, double expected)
    {
        Assert.Equal(expected, LossStreakCalculator.ChanceOfStreak(lossChance, streak, bets));
    }

    [Fact]
    public void ChanceOfStreak_LongStreaksStayAChance()
    {
        double chance = LossStreakCalculator.ChanceOfStreak(0.999999, LossStreakCalculator.MaxStreak, LossStreakCalculator.MaxNumberOfBets);

        Assert.InRange(chance, 0.9, 1);
    }

    [Fact]
    public void ChanceOfStreak_RefusesBadArguments()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LossStreakCalculator.ChanceOfStreak(double.NaN, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => LossStreakCalculator.ChanceOfStreak(1.1, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => LossStreakCalculator.ChanceOfStreak(0.5, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => LossStreakCalculator.ChanceOfStreak(0.5, 1, -1));
    }

    [Fact]
    public void Calculate_Doubling()
    {
        // 1 + 2 + 4 + 8 + 16 + 32 = 63 fits in 100, the 64 after it does not
        var result = LossStreakCalculator.Calculate(Input());

        Assert.Equal(6, result.LongestStreak);
        Assert.False(result.IsCapped);
        Assert.Equal(new[] { 1m, 2, 4, 8, 16, 32 }, result.Rows.Select(r => r.Bet));
        Assert.Equal(new[] { 1m, 3, 7, 15, 31, 63 }, result.Rows.Select(r => r.TotalBet));
        Assert.Equal(new decimal?[] { 1, 1, 1, 1, 1, null }, result.Rows.Select(r => r.ProfitIfNextWins));
        Assert.Equal(0.505 * 0.505 * 0.505, result.Rows[2].Probability, 14);
        Assert.Equal(LossStreakCalculator.ChanceOfStreak(0.505, 6, 1000), result.StreakChance!.Value, 14);
        Assert.Equal(100m, result.MinimumIncrease);
    }

    [Fact]
    public void Calculate_ABalanceThatIsUsedUpExactly_CountsTheLastBet()
    {
        Assert.Equal(6, LossStreakCalculator.Calculate(Input(balance: 63)).LongestStreak);
        Assert.Equal(5, LossStreakCalculator.Calculate(Input(balance: 62.99999999m)).LongestStreak);
    }

    [Fact]
    public void Calculate_NoIncrease()
    {
        var result = LossStreakCalculator.Calculate(Input(balance: 5, increase: 0));

        Assert.Equal(5, result.LongestStreak);
        Assert.Equal(new decimal?[] { 0, -1, -2, -3, null }, result.Rows.Select(r => r.ProfitIfNextWins));
    }

    [Fact]
    public void Calculate_ABalanceBelowTheBaseBet_SurvivesNothing()
    {
        var result = LossStreakCalculator.Calculate(Input(balance: 0.5m));

        Assert.Empty(result.Rows);
        Assert.Equal(0, result.LongestStreak);
        Assert.Null(result.StreakChance);
    }

    [Theory]
    [InlineData(1.5)]
    [InlineData(1.98)]
    [InlineData(3)]
    [InlineData(9.9)]
    public void MinimumIncrease_RecoversAndSlightlyLessDoesNot(double payoutValue)
    {
        decimal payout = (decimal)payoutValue;
        decimal increase = LossStreakCalculator.MinimumIncrease(payout)!.Value;

        Assert.True(WorstNet(payout, increase) >= 0);
        Assert.True(WorstNet(payout, increase * 0.99m) < 0);
    }

    /// <summary>The lowest net profit, in base bets, of a win after up to a few hundred losses.</summary>
    static decimal WorstNet(decimal payout, decimal increase)
    {
        decimal bet = 1, lost = 0, worst = decimal.MaxValue;
        while (bet < 1e20m)
        {
            worst = Math.Min(worst, bet * (payout - 1) - lost);
            lost += bet;
            bet *= 1 + increase / 100;
        }
        return worst;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0.99)]
    public void MinimumIncrease_NoneWhenAWinPaysNothing(double payout)
    {
        Assert.Null(LossStreakCalculator.MinimumIncrease((decimal)payout));
    }

    [Fact]
    public void ChanceAndPayout_AreEachOthersInverse()
    {
        Assert.Equal(2m, LossStreakCalculator.PayoutForChance(49.5m, 1));
        Assert.Equal(49.5m, LossStreakCalculator.ChanceForPayout(2, 1));
        Assert.Null(LossStreakCalculator.PayoutForChance(0, 1));
        Assert.Null(LossStreakCalculator.ChanceForPayout(-1, 1));
        Assert.Null(LossStreakCalculator.PayoutForChance(50, 100));
        Assert.Null(LossStreakCalculator.PayoutForChance(0.0000000000000000000000000001m, 1));
    }

    public static TheoryData<LossStreakInput, LossStreakError> BadInputs => new()
    {
        { Input(balance: 0), LossStreakError.Balance },
        { Input(balance: -1), LossStreakError.Balance },
        { Input(baseBet: 0), LossStreakError.BaseBet },
        { Input(baseBet: -1), LossStreakError.BaseBet },
        { Input(chance: 0), LossStreakError.Chance },
        { Input(chance: 100), LossStreakError.Chance },
        { Input(chance: 0.0000000000000000000000000001m), LossStreakError.Chance },
        { Input(edge: -0.1m), LossStreakError.Edge },
        { Input(edge: 100), LossStreakError.Edge },
        { Input(increase: -1), LossStreakError.Increase },
        { Input(bets: 0), LossStreakError.NumberOfBets },
        { Input(bets: LossStreakCalculator.MaxNumberOfBets + 1), LossStreakError.NumberOfBets },
    };

    [Theory]
    [MemberData(nameof(BadInputs))]
    public void BadInput_IsRefused(LossStreakInput input, LossStreakError expected)
    {
        Assert.Equal(expected, LossStreakCalculator.Validate(input));
        Assert.Throws<ArgumentException>(() => LossStreakCalculator.Calculate(input));
    }

    [Fact]
    public void Calculate_VeryLongStreaks_StopAtTheCaps()
    {
        var result = LossStreakCalculator.Calculate(Input(balance: 1000000000, baseBet: 0.00000001m, increase: 0));

        Assert.True(result.IsCapped);
        Assert.Equal(LossStreakCalculator.MaxStreak, result.LongestStreak);
        Assert.Equal(LossStreakCalculator.MaxRows, result.Rows.Count);
        Assert.Equal(0, result.StreakChance);
    }

    [Fact]
    public void Calculate_ExactlyTheLongestCountedStreak_IsNotCapped()
    {
        var result = LossStreakCalculator.Calculate(Input(balance: LossStreakCalculator.MaxStreak, increase: 0));

        Assert.Equal(LossStreakCalculator.MaxStreak, result.LongestStreak);
        Assert.False(result.IsCapped);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(0.001)]
    [InlineData(1e27)]
    public void Calculate_TheLargestNumbers_DoNotOverflow(double increase)
    {
        foreach (decimal chance in new[] { 0.000001m, 50m, 99.999999m })
            foreach (decimal baseBet in new[] { 0.0000000000000000000000000001m, 1m, decimal.MaxValue })
            {
                var result = LossStreakCalculator.Calculate(Input(decimal.MaxValue, baseBet, chance, 1, (decimal)increase));

                Assert.True(result.LongestStreak >= 1);
                Assert.InRange(result.StreakChance!.Value, 0, 1);
            }
    }
}
