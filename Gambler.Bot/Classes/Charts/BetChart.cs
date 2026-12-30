using Avalonia.Media;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gambler.Bot.Classes.Charts
{
    public enum BetSeriesKind
    {
        Line,
        /// <summary>A line with the space between it and zero filled.</summary>
        Area,
        /// <summary>Only the part above zero, filled without a line. With two points per bet it looks like bars.</summary>
        AboveZero,
        /// <summary>Only the part below zero, filled without a line.</summary>
        BelowZero,
        Bars
    }

    /// <summary>One set of points on a chart.</summary>
    /// <param name="Name">The key of its name in the texts of <see cref="Loc"/>.</param>
    /// <param name="ColourByWin">Colours each point, and the line leading up to it, green for a win and red for a loss.</param>
    /// <param name="ShowPoints">Draws a dot on every point.</param>
    /// <param name="RightAxis">Measures it on the right axis, for values that are not in the unit of the left one.</param>
    public record BetSeries(string Name, RealTimeDataCollection Points, Color Colour, BetSeriesKind Kind = BetSeriesKind.Line,
        bool Dashed = false, bool ColourByWin = false, bool ShowPoints = false, bool RightAxis = false, double FillOpacity = 0.35)
    {
        /// <summary>Filled in for the {0} in the name.</summary>
        public object? NameArgument { get; init; }
        internal string NameText => NameArgument == null ? Loc.Text(Name) : Loc.Text(Name, NameArgument);
    }

    /// <summary>
    /// What a chart shows. <see cref="BetChartControl"/> draws it, in the current language:
    /// the titles are keys of the texts in <see cref="Loc"/>.
    /// </summary>
    public record BetChart(string Title, IReadOnlyList<BetSeries> Series, string YTitle)
    {
        /// <summary>Whole and small amounts alike, down to a satoshi.</summary>
        public const string AmountFormat = "0.########";

        public string XTitle { get; init; } = "Charts.Bet";
        /// <summary>Fixed ends for the bottom axis. By default it follows the points.</summary>
        public double? XMin { get; init; }
        public double? XMax { get; init; }
        /// <summary>A number format, or the key of a text with one.</summary>
        public string XFormat { get; init; } = "0";
        /// <summary>
        /// Keeps zero on the bottom axis and ends it on whole steps, so it only changes now and then
        /// instead of with every new outermost point.
        /// </summary>
        public bool XWholeSteps { get; init; }
        public double? YMin { get; init; }
        public double? YMax { get; init; }
        public string YFormat { get; init; } = AmountFormat;
        /// <summary>Puts the left axis on a <see cref="LogScale"/>. Only for counts: it has no room below zero.</summary>
        public bool YLog { get; init; }
        /// <summary>The right axis. Only shown when a series uses it.</summary>
        public string? RightTitle { get; init; }
        public string RightFormat { get; init; } = AmountFormat;

        /// <summary>Widens a range to zero and to whole steps of 1, 2, 5, 10, 20 and so on, with room for half a bar at the ends.</summary>
        internal static (double Min, double Max, double Step) WholeSteps(double min, double max)
        {
            const int maxSteps = 12;
            min = Math.Min(min, 0) - 0.5;
            max = Math.Max(max, 0) + 0.5;
            for (double unit = 1; ; unit *= 10)
            {
                double step = new[] { unit, 2 * unit, 5 * unit }.FirstOrDefault(s => (max - min) / s <= maxSteps);
                if (step > 0)
                    return (Math.Floor(min / step) * step, Math.Ceiling(max / step) * step, step);
            }
        }
    }

    /// <summary>The shaded part of the bottom axis where a dice roll wins.</summary>
    public record WinZone(double From, double To);
}
