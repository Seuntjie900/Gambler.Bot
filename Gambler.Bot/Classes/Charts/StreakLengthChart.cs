using Avalonia.Media;
using System.Collections.Generic;
using System.Linq;

namespace Gambler.Bot.Classes.Charts
{
    /// <summary>
    /// How often each length of streak happened: losing streaks to the left of zero, winning streaks to the right.
    /// Every length has its own place, also when it hasn't happened, so the bars stay put as streaks come in.
    /// </summary>
    public class StreakLengthChart
    {
        const double HalfBar = 0.45;

        readonly RealTimeDataCollection losses = new();
        readonly RealTimeDataCollection wins = new();

        public BetChart Chart { get; }

        public StreakLengthChart()
        {
            Chart = new BetChart(null, new[]
            {
                new BetSeries("Charts.LosingStreaks", losses, Colors.Red, BetSeriesKind.AboveZero, FillOpacity: 1),
                new BetSeries("Charts.WinningStreaks", wins, Colors.Green, BetSeriesKind.AboveZero, FillOpacity: 1)
            }, "Charts.Times")
            {
                XTitle = "Charts.StreakLength",
                XFormat = "Charts.StreakLength.Format",
                XWholeSteps = true,
                YMin = 0,
                YFormat = "0.#"
            };
        }

        /// <summary>The outlines of the bars. Making them needs no UI thread.</summary>
        public sealed record Bars(IList<SimpleDataPoint> Losses, IList<SimpleDataPoint> Wins)
        {
            /// <param name="streaks">How often each streak happened, by length. Losing streaks have a negative length.</param>
            public static Bars From(IEnumerable<KeyValuePair<long, long>> streaks)
            {
                var sorted = streaks.Where(s => s.Value > 0).OrderBy(s => s.Key).ToList();
                return new Bars(
                    sorted.Where(s => s.Key < 0).SelectMany(Outline).ToList(),
                    sorted.Where(s => s.Key > 0).SelectMany(Outline).ToList());
            }

            /// <summary>Up, across and down again, so nothing is drawn between two bars.</summary>
            static IEnumerable<SimpleDataPoint> Outline(KeyValuePair<long, long> streak)
            {
                SimpleDataPoint Corner(double side, double height) =>
                    new(streak.Key + side, height, streak.Key > 0, streak.Key) { Shown = streak.Value };

                yield return Corner(-HalfBar, 0);
                yield return Corner(-HalfBar, streak.Value);
                yield return Corner(HalfBar, streak.Value);
                yield return Corner(HalfBar, 0);
            }
        }

        /// <summary>Replaces the bars. Must be called on the UI thread.</summary>
        public void Show(Bars bars)
        {
            losses.ReplaceAll(bars.Losses);
            wins.ReplaceAll(bars.Wins);
        }
    }
}
