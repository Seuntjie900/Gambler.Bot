using System;
using System.Collections.Generic;

namespace Gambler.Bot.Strategies.Helpers
{
    /// <summary>What a loss streak is worked out from. Chance, edge and increase are in percent.</summary>
    public sealed record LossStreakInput(decimal Balance, decimal BaseBet, decimal Chance, decimal Edge, decimal IncreaseOnLoss, int NumberOfBets);

    /// <summary>The first value in a <see cref="LossStreakInput"/> that cannot be used.</summary>
    public enum LossStreakError
    {
        None, Balance, BaseBet, Chance, Edge, Increase, NumberOfBets
    }

    /// <summary>The state after a number of losses in a row, starting from the base bet.</summary>
    /// <param name="Loss">How many bets in a row were lost.</param>
    /// <param name="Bet">The amount of the last of those bets.</param>
    /// <param name="TotalBet">Everything lost so far.</param>
    /// <param name="ProfitIfNextWins">
    /// Net profit of the whole sequence if the next bet wins, or null if the balance cannot cover that bet.
    /// </param>
    /// <param name="Probability">The chance (0 to 1) that a sequence starts with this many losses.</param>
    public sealed record LossStreakRow(int Loss, decimal Bet, decimal TotalBet, decimal? ProfitIfNextWins, double Probability);

    /// <param name="Rows">One row per loss, at most <see cref="LossStreakCalculator.MaxRows"/>.</param>
    /// <param name="LongestStreak">How many losses in a row the balance can pay for. After that the next bet cannot be placed.</param>
    /// <param name="IsCapped">The balance lasts longer than <see cref="LossStreakCalculator.MaxStreak"/>, where the count stops.</param>
    /// <param name="StreakChance">
    /// The chance (0 to 1) of <paramref name="LongestStreak"/> losses in a row at least once in the number of
    /// bets, or null if the balance does not cover even one bet.
    /// </param>
    /// <param name="MinimumIncrease">
    /// The smallest increase in percent with which a win recovers all earlier losses after any number of
    /// losses, or null if none does because a win pays no more than the bet.
    /// </param>
    public sealed record LossStreakResult(IReadOnlyList<LossStreakRow> Rows, int LongestStreak, bool IsCapped, double? StreakChance, decimal? MinimumIncrease);

    /// <summary>The maths of raising the bet by a fixed percentage after every loss (martingale).</summary>
    public static class LossStreakCalculator
    {
        /// <summary>Rows in a result. Longer streaks are still counted, but not listed.</summary>
        public const int MaxRows = 1000;

        /// <summary>The longest streak that is counted.</summary>
        public const int MaxStreak = 100_000;

        public const int MaxNumberOfBets = 10_000_000;

        /// <summary>The payout multiplier for a chance to win, or null if there is none.</summary>
        public static decimal? PayoutForChance(decimal chance, decimal edge) => Divide(100m - edge, chance);

        /// <summary>The chance to win in percent for a payout multiplier, or null if there is none.</summary>
        public static decimal? ChanceForPayout(decimal payout, decimal edge) => Divide(100m - edge, payout);

        static decimal? Divide(decimal returned, decimal by)
        {
            if (returned <= 0 || by <= 0)
                return null;
            try
            {
                return returned / by;
            }
            catch (OverflowException)
            {
                return null;
            }
        }

        public static LossStreakError Validate(LossStreakInput input)
        {
            if (input.Balance <= 0)
                return LossStreakError.Balance;
            if (input.BaseBet <= 0)
                return LossStreakError.BaseBet;
            if (input.Edge < 0 || input.Edge >= 100)
                return LossStreakError.Edge;
            if (input.Chance <= 0 || input.Chance >= 100 || PayoutForChance(input.Chance, input.Edge) == null)
                return LossStreakError.Chance;
            if (input.IncreaseOnLoss < 0)
                return LossStreakError.Increase;
            if (input.NumberOfBets < 1 || input.NumberOfBets > MaxNumberOfBets)
                return LossStreakError.NumberOfBets;
            return LossStreakError.None;
        }

        /// <exception cref="ArgumentException"><see cref="Validate"/> finds an error in the input.</exception>
        public static LossStreakResult Calculate(LossStreakInput input)
        {
            LossStreakError error = Validate(input);
            if (error != LossStreakError.None)
                throw new ArgumentException($"{error} cannot be used.", nameof(input));

            decimal payout = PayoutForChance(input.Chance, input.Edge)!.Value;
            decimal multiplier = 1m + input.IncreaseOnLoss / 100m;
            double lossChance = (double)((100m - input.Chance) / 100m);

            var rows = new List<LossStreakRow>();
            int streak = 0;
            decimal total = 0;
            decimal? next = input.BaseBet <= input.Balance ? input.BaseBet : null;
            while (next is decimal bet && streak < MaxStreak)
            {
                streak++;
                total += bet;
                next = NextBet(bet, multiplier, input.Balance - total);
                if (rows.Count < MaxRows)
                    rows.Add(new LossStreakRow(streak, bet, total, next is decimal n ? NetProfit(n, payout, total) : null, Math.Pow(lossChance, streak)));
            }

            return new LossStreakResult(
                rows,
                streak,
                next != null,
                streak == 0 ? null : ChanceOfStreak(lossChance, streak, input.NumberOfBets),
                MinimumIncrease(payout));
        }

        /// <summary>The next bet, or null if what is left does not cover it.</summary>
        static decimal? NextBet(decimal bet, decimal multiplier, decimal left)
        {
            try
            {
                decimal next = bet * multiplier;
                return next <= left ? next : null;
            }
            catch (OverflowException)
            {
                // too large for a decimal, so also more than any balance
                return null;
            }
        }

        static decimal? NetProfit(decimal bet, decimal payout, decimal lost)
        {
            try
            {
                return bet * (payout - 1m) - lost;
            }
            catch (OverflowException)
            {
                return null;
            }
        }

        /// <summary>
        /// The smallest increase on loss, in percent and rounded up to 4 decimals, with which a win recovers
        /// all earlier losses however long the streak was. Null if no increase does.
        /// </summary>
        /// <remarks>
        /// With multiplier m and a win paying r = payout - 1 times the bet, a win after n losses nets
        /// m^n * r - (m^n - 1) / (m - 1) base bets. That stays at or above zero for every n only when
        /// r * (m - 1) is at least 1. At exactly 1 every win nets r base bets, the same as a win at the first bet.
        /// </remarks>
        public static decimal? MinimumIncrease(decimal payout)
        {
            if (payout <= 1)
                return null;
            try
            {
                return Math.Ceiling(100m / (payout - 1m) * 10000m) / 10000m;
            }
            catch (OverflowException)
            {
                return null;
            }
        }

        /// <summary>The exact chance (0 to 1) of at least one run of <paramref name="streak"/> or more losses in a number of bets.</summary>
        /// <param name="lossChance">The chance (0 to 1) to lose one bet.</param>
        /// <remarks>
        /// The first such run ends at bet n if it starts after a win at bet n - streak and there was no run
        /// before that win. With S(n) the chance of no run in n bets, that is S(n - streak - 1) * win * loss^streak.
        /// These cannot happen together, so their sum is the answer.
        /// </remarks>
        public static double ChanceOfStreak(double lossChance, int streak, int numberOfBets)
        {
            if (!(lossChance >= 0 && lossChance <= 1))
                throw new ArgumentOutOfRangeException(nameof(lossChance));
            if (streak < 1)
                throw new ArgumentOutOfRangeException(nameof(streak));
            if (numberOfBets < 0)
                throw new ArgumentOutOfRangeException(nameof(numberOfBets));
            if (numberOfBets < streak)
                return 0;

            double run = Math.Pow(lossChance, streak);
            double winThenRun = (1 - lossChance) * run;
            double hit = run;
            if (winThenRun == 0)
                return hit;

            // the last streak + 1 values of S; index n % length holds S(n - streak - 1) until S(n) replaces it.
            // S is 1 for fewer bets than the streak
            int length = streak + 1;
            var none = new double[length];
            Array.Fill(none, 1.0);
            double current = 1 - run;
            none[streak] = current;
            int slot = 0;
            for (int n = streak + 1; n <= numberOfBets; n++)
            {
                double first = none[slot] * winThenRun;
                hit += first;
                current = Math.Max(0, current - first);
                none[slot] = current;
                if (++slot == length)
                    slot = 0;
            }
            return Math.Min(1, hit);
        }
    }
}
