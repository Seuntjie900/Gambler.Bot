using System;
using System.Collections.Generic;

namespace Gambler.Bot.Classes.Charts
{
    /// <summary>
    /// A logarithmic axis for counts. It starts at a half instead of at zero, which has no place on a log scale,
    /// so something that happened once still gets a bar.
    /// </summary>
    public static class LogScale
    {
        const double Start = 0.5;

        /// <summary>Where a count goes on the axis. The foot of the axis is 0, and each factor of ten is 1 higher.</summary>
        public static double Position(double count) => count <= Start ? 0 : Math.Log10(count / Start);

        /// <summary>The counts to label on an axis that ends at a position: 1, 10, 100 and so on, with 2 and 5 on a short axis.</summary>
        public static IReadOnlyList<double> Ticks(double end)
        {
            const double shortAxis = 2.5;
            var steps = end <= shortAxis ? new double[] { 1, 2, 5 } : new double[] { 1 };
            var ticks = new List<double>();
            for (double unit = 1; Position(unit) <= end; unit *= 10)
                foreach (double step in steps)
                    if (Position(step * unit) <= end)
                        ticks.Add(step * unit);
            return ticks;
        }
    }
}
