using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Charts;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using System;
using System.Collections.Specialized;
using System.Linq;

namespace Gambler.Bot.Classes.Charts
{
    /// <summary>Draws a <see cref="BetChart"/>. Use it from the UI thread only.</summary>
    public class BetChartControl : CartesianChart
    {
        /// <summary>With more points than this the dots run into each other, so only the line is drawn.</summary>
        const int MaxDots = 2000;

        public static readonly StyledProperty<BetChart?> DataProperty = AvaloniaProperty.Register<BetChartControl, BetChart?>(nameof(Data));
        public static readonly StyledProperty<WinZone?> WinZoneProperty = AvaloniaProperty.Register<BetChartControl, WinZone?>(nameof(WinZone));

        /// <summary>The chart to show.</summary>
        public BetChart? Data { get => GetValue(DataProperty); set => SetValue(DataProperty, value); }
        /// <summary>The part of the bottom axis to shade, if any.</summary>
        public WinZone? WinZone { get => GetValue(WinZoneProperty); set => SetValue(WinZoneProperty, value); }

        static readonly DashStyle Dashes = new(new double[] { 6, 4 }, 0);

        readonly NumericalAxis xAxis = new();
        readonly NumericalAxis yAxis = new();
        readonly NumericalAxis rightAxis = new() { Position = ChartAxisPosition.Right, ShowGridLines = false };
        /// <summary>Whether to show the legend on a chart that has one.</summary>
        public bool AllowLegend { get; set; } = true;

        BetChart? chart;
        bool attached;

        public BetChartControl()
        {
            // it only animates a chart opening, which would run again on every switch
            IsAnimationEnabled = false;
            IsTooltipEnabled = true;
            // at the bottom it overlaps the axis title
            LegendPosition = LegendPosition.Top;
            HorizontalAxis = xAxis;
            VerticalAxis = yAxis;
        }

        protected override Type StyleKeyOverride => typeof(CartesianChart);

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == DataProperty)
                Show(Data);
            else if (change.Property == WinZoneProperty)
                ShowWinZone(WinZone);
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            attached = true;
            Watch(chart, true);
            FitToPoints();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            // the points outlive this control, so don't let them hold on to it
            Watch(chart, false);
            attached = false;
        }

        void Watch(BetChart? watched, bool on)
        {
            if (watched == null || !attached)
                return;
            foreach (var series in watched.Series)
            {
                series.Points.CollectionChanged -= OnPointsChanged;
                if (on)
                    series.Points.CollectionChanged += OnPointsChanged;
            }
        }

        void OnPointsChanged(object? sender, NotifyCollectionChangedEventArgs e) => FitToPoints();

        void Show(BetChart? newChart)
        {
            Watch(chart, false);
            chart = newChart;
            Watch(chart, true);
            SuspendUpdates();
            try
            {
                Series.Clear();
                if (chart == null)
                    return;
                Title = chart.Title;
                xAxis.Title = chart.XTitle;
                xAxis.LabelFormat = chart.XFormat;
                // with nothing on the left axis its numbers mean nothing
                bool onlyRight = chart.Series.Count > 0 && chart.Series.All(s => s.RightAxis);
                yAxis.ShowLabels = !onlyRight;
                yAxis.Title = onlyRight ? null : chart.YTitle;
                yAxis.LabelFormat = chart.YFormat;
                rightAxis.Title = chart.RightTitle;
                rightAxis.LabelFormat = chart.RightFormat;
                SecondaryVerticalAxis = chart.Series.Any(s => s.RightAxis) ? rightAxis : null;
                ShowLegend = AllowLegend && (chart.Series.Count > 1 || chart.RightTitle != null);
                foreach (var series in chart.Series)
                    Series.Add(Create(series, chart));
                FitToPoints();
            }
            finally
            {
                ResumeUpdates();
            }
        }

        /// <summary>
        /// Ends the bottom axis at the first and last bet. By itself
        /// the chart rounds the ends, which leaves empty space beside the line.
        /// </summary>
        void FitToPoints()
        {
            if (chart == null)
                return;
            double? min = chart.XMin, max = chart.XMax;
            if (min == null && max == null)
            {
                foreach (var points in chart.Series.Select(s => s.Points).Where(p => p.Count > 0))
                {
                    min = Math.Min(min ?? double.MaxValue, points[0].Bet);
                    max = Math.Max(max ?? double.MinValue, points[^1].Bet);
                }
                if (min == max && !chart.XWholeSteps)
                    min = max = null;
            }
            double? step = null;
            if (chart.XWholeSteps)
                (min, max, step) = BetChart.WholeSteps(min ?? 0, max ?? 0);
            xAxis.MajorStep = step;
            xAxis.Minimum = min;
            xAxis.Maximum = max;
            FitFlatLine();
            for (int i = 0; i < chart.Series.Count; i++)
                Series[i].ShowMarkers = chart.Series[i].ShowPoints && chart.Series[i].Points.Count <= MaxDots;
        }

        /// <summary>
        /// Gives a line that never changes, such as a flat bet, an axis to match. By itself the chart shows
        /// at least 0 to 1, which puts a small amount right on the bottom of the chart.
        /// </summary>
        void FitFlatLine()
        {
            double? min = chart!.YMin, max = chart.YMax;
            var series = chart.Series.Where(s => !s.RightAxis).ToList();
            double? flat = series.FirstOrDefault(s => s.Points.Count > 0)?.Points[0].Value;
            if (max == null && flat is double value && value != 0
                && series.All(s => s.Points.All(p => p.Value == value)))
            {
                min ??= Math.Min(0, value * 2);
                max = Math.Max(0, value * 2);
            }
            yAxis.Minimum = min;
            yAxis.Maximum = max;
        }

        void ShowWinZone(WinZone? zone)
        {
            Annotations.Clear();
            if (zone != null)
                Annotations.Add(new BandAnnotation
                {
                    Orientation = Avalonia.Layout.Orientation.Vertical,
                    FromValue = zone.From,
                    ToValue = zone.To,
                    Fill = new SolidColorBrush(Colors.Green, 0.16)
                });
        }

        /// <summary>Both halves of a bar chart have a point on every bet; name the one that shows there.</summary>
        static string NameFor(BetSeries series, SimpleDataPoint point) => series.Kind switch
        {
            BetSeriesKind.AboveZero when point.Value < 0 => "Losing streak",
            BetSeriesKind.BelowZero when point.Value > 0 => "Winning streak",
            _ => series.Name
        };

        static CartesianSeries Create(BetSeries series, BetChart chart)
        {
            var brush = new SolidColorBrush(series.Colour);
            var fill = new SolidColorBrush(series.Colour, series.FillOpacity);
            CartesianSeries result = series.Kind switch
            {
                BetSeriesKind.Area => new AreaRangeSeries
                {
                    HighPath = nameof(SimpleDataPoint.High),
                    LowPath = nameof(SimpleDataPoint.Low),
                    Fill = fill
                },
                // not a bar series: that gives every bar a place of its own instead of its bet number,
                // which scrambles the lines on the same chart when they have other bets
                BetSeriesKind.AboveZero => new AreaRangeSeries
                {
                    HighPath = nameof(SimpleDataPoint.High),
                    LowPath = nameof(SimpleDataPoint.Zero),
                    ShowLines = false,
                    FillOpacity = 1,
                    Fill = fill
                },
                BetSeriesKind.BelowZero => new AreaRangeSeries
                {
                    HighPath = nameof(SimpleDataPoint.Zero),
                    LowPath = nameof(SimpleDataPoint.Low),
                    ShowLines = false,
                    FillOpacity = 1,
                    Fill = fill
                },
                BetSeriesKind.Bars => new BarSeries { ValuePath = nameof(SimpleDataPoint.Value), BarWidth = 0.9, Fill = brush },
                _ => new LineSeries { ValuePath = nameof(SimpleDataPoint.Value) }
            };
            result.Title = series.Name;
            result.YAxisPosition = series.RightAxis ? YAxisPosition.Secondary : YAxisPosition.Primary;
            var format = series.RightAxis ? chart.RightFormat : chart.YFormat;
            result.CategoryPath = nameof(SimpleDataPoint.Argument);
            if (series.Kind is BetSeriesKind.Line or BetSeriesKind.Area)
            {
                result.Stroke = brush;
                result.StrokeThickness = series.Dashed ? 1.5 : 1;
            }
            if (series.Dashed)
                result.StrokeDashStyle = Dashes;
            if (series.ColourByWin)
                result.PointBrushPath = nameof(SimpleDataPoint.Brush);
            result.MarkerSize = 4;
            // the chart's own tooltip rounds to two decimals, which shows most amounts as 0.00
            result.TooltipTemplate = new FuncDataTemplate<TooltipDataContext>((tip, _) => new TextBlock
            {
                Text = tip?.DataItem is SimpleDataPoint point
                    ? $"{chart.XTitle} {point.Bet.ToString(chart.XFormat)}\n{NameFor(series, point)}: {point.Shown.ToString(format)}"
                    : null
            });
            result.ItemsSource = series.Points;
            return result;
        }
    }
}
