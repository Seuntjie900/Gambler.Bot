namespace Gambler.Bot.Classes.Charts
{
    /// <summary>
    /// The ends of an axis that follows its values, but only moves when it has to. Fitting it tightly to every
    /// new value makes the whole chart jump all the time when bets come in fast.
    /// </summary>
    public class StickyRange
    {
        /// <summary>The space beyond the values, as a part of their range.</summary>
        const double Space = 0.05;
        /// <summary>The space on a side the values just grew out of, as they will likely grow further.</summary>
        const double GrowthSpace = 0.15;
        /// <summary>The values may shrink to this part of the axis before it follows.</summary>
        const double LeastUsed = 0.6;

        (double Min, double Max)? held;

        /// <summary>Fits tightly again the next time.</summary>
        public void Reset() => held = null;

        /// <param name="onZero">The values are filled down to zero, so there is no space beyond an end at zero.</param>
        public (double Min, double Max) Fit(double low, double high, bool onZero)
        {
            bool lowOnZero = onZero && low == 0, highOnZero = onZero && high == 0;
            if (held is var (min, max) && min <= low && max >= high && high - low >= LeastUsed * (max - min)
                && (!lowOnZero || min == 0) && (!highOnZero || max == 0))
                return (min, max);

            double below = held is { } a && low < a.Min ? GrowthSpace : Space;
            double above = held is { } b && high > b.Max ? GrowthSpace : Space;
            double size = high - low;
            var fitted = (lowOnZero ? 0 : low - below * size, highOnZero ? 0 : high + above * size);
            held = fitted;
            return fitted;
        }
    }
}
