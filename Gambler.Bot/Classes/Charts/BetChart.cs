using Avalonia.Media;
using System.Collections.Generic;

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
    /// <param name="ColourByWin">Colours each point, and the line leading up to it, green for a win and red for a loss.</param>
    /// <param name="ShowPoints">Draws a dot on every point.</param>
    /// <param name="RightAxis">Measures it on the right axis, for values that are not in the unit of the left one.</param>
    public record BetSeries(string Name, RealTimeDataCollection Points, Color Colour, BetSeriesKind Kind = BetSeriesKind.Line,
        bool Dashed = false, bool ColourByWin = false, bool ShowPoints = false, bool RightAxis = false, double FillOpacity = 0.35);

    /// <summary>What a chart shows. <see cref="BetChartControl"/> draws it.</summary>
    public record BetChart(string Title, IReadOnlyList<BetSeries> Series, string YTitle)
    {
        /// <summary>Whole and small amounts alike, down to a satoshi.</summary>
        public const string AmountFormat = "0.########";

        public string XTitle { get; init; } = "Bet";
        /// <summary>Fixed ends for the bottom axis. By default it follows the points.</summary>
        public double? XMin { get; init; }
        public double? XMax { get; init; }
        public double? YMin { get; init; }
        public double? YMax { get; init; }
        public string YFormat { get; init; } = AmountFormat;
        /// <summary>The right axis. Only shown when a series uses it.</summary>
        public string? RightTitle { get; init; }
        public string RightFormat { get; init; } = AmountFormat;
    }

    /// <summary>The shaded part of the bottom axis where a dice roll wins.</summary>
    public record WinZone(double From, double To);
}
