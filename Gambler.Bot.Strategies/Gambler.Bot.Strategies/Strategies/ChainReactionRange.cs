using Gambler.Bot.Common.Games.RangeDice;
using System;

namespace Gambler.Bot.Strategies.Strategies.ChainReactionModels
{
    /// <summary>The range of a range dice bet, for rules that change it. Every change keeps it on the dice.</summary>
    internal readonly record struct RollRange(RangeDiceType Type, decimal Min, decimal Max, decimal Min2, decimal Max2)
    {
        // a roll must be strictly between the ends to win
        const decimal Smallest = 0.02m;
        const decimal Step = 0.01m;

        public static RollRange Of(PlaceRangeDiceBet bet) => new(bet.Type, bet.Min, bet.Max, bet.Min2, bet.Max2);

        public void ApplyTo(PlaceRangeDiceBet bet)
        {
            bet.Min = Min;
            bet.Max = Max;
            if (Type == RangeDiceType.Double)
            {
                bet.Min2 = Min2;
                bet.Max2 = Max2;
            }
        }

        static decimal WholeSteps(decimal value) => Math.Floor(value / Step) * Step;

        bool Two => Type == RangeDiceType.Double;
        decimal Lowest => Two ? Math.Min(Min, Min2) : Min;
        decimal Highest => Two ? Math.Max(Max, Max2) : Max;

        /// <summary>The chance to win, betting inside or outside the range.</summary>
        public decimal Chance(decimal maxRoll, bool outside)
            => Two ? Max - Min + Max2 - Min2 - 2 * Step
                : outside ? maxRoll - Max + Min
                : Max - Min - Step;

        /// <summary>Moves the range up, or down for a negative number, as far as the dice go.</summary>
        public RollRange Move(decimal by, decimal maxRoll)
        {
            by = Math.Max(-Lowest, Math.Min(by, maxRoll - Highest));
            return this with { Min = Min + by, Max = Max + by, Min2 = Two ? Min2 + by : Min2, Max2 = Two ? Max2 + by : Max2 };
        }

        /// <summary>Puts the range in the middle of the dice.</summary>
        public RollRange Centre(decimal maxRoll) => Move(WholeSteps((maxRoll - Lowest - Highest) / 2), maxRoll);

        /// <summary>
        /// Makes the range wider, or narrower for a negative number, by the same amount on both ends.
        /// Stops where a win would no longer pay more than the bet, or where two ranges would touch.
        /// </summary>
        public RollRange Widen(decimal by, decimal maxRoll, decimal edge, bool outside)
        {
            if (Two)
            {
                decimal width = Max - Min, width2 = Max2 - Min2;
                decimal gap = Math.Max(Min, Min2) - Math.Min(Max, Max2);
                by = Math.Min(by, Math.Max(0, Math.Min(gap, (maxRoll - edge - width - width2) / 2)));
                by = Math.Max(by, Math.Min(0, Smallest - Math.Min(width, width2)));
                decimal lower = WholeSteps(by / 2), upper = by - lower;
                return this with
                {
                    Min = Math.Max(0, Min - lower),
                    Max = Math.Min(maxRoll, Max + upper),
                    Min2 = Math.Max(0, Min2 - lower),
                    Max2 = Math.Min(maxRoll, Max2 + upper),
                };
            }
            decimal size = Max - Min;
            decimal least = outside ? edge + Step : Smallest;
            decimal most = outside ? maxRoll - Step : maxRoll - edge;
            by = Math.Max(Math.Min(0, least - size), Math.Min(by, Math.Max(0, most - size)));
            decimal down = WholeSteps(by / 2);
            return (this with { Min = Min - down, Max = Max + by - down }).Move(0, maxRoll);
        }
    }
}
