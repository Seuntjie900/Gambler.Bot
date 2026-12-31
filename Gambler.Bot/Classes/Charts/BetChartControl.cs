using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using ScottPlot;
using ScottPlot.Avalonia;
using ScottPlot.Panels;
using ScottPlot.Plottables;
using ScottPlot.TickGenerators;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using Colors = Avalonia.Media.Colors;

namespace Gambler.Bot.Classes.Charts
{
    /// <summary>Draws a <see cref="BetChart"/>. Use it from the UI thread only.</summary>
    public class BetChartControl : Panel
    {
        /// <summary>The shortest time between two updates, so fast betting doesn't redraw for every bet.</summary>
        static readonly TimeSpan UpdateInterval = TimeSpan.FromMilliseconds(33);
        /// <summary>How far from a point the mouse still shows its tooltip.</summary>
        const double TipReach = 15;

        public static readonly StyledProperty<BetChart?> DataProperty = AvaloniaProperty.Register<BetChartControl, BetChart?>(nameof(Data));
        public static readonly StyledProperty<WinZone?> WinZoneProperty = AvaloniaProperty.Register<BetChartControl, WinZone?>(nameof(WinZone));

        /// <summary>The chart to show.</summary>
        public BetChart? Data { get => GetValue(DataProperty); set => SetValue(DataProperty, value); }
        /// <summary>The part of the bottom axis to shade, if any.</summary>
        public WinZone? WinZone { get => GetValue(WinZoneProperty); set => SetValue(WinZoneProperty, value); }
        /// <summary>Whether to show the legend on a chart that has one.</summary>
        public bool AllowLegend { get; set; } = true;

        readonly AvaPlot view = new() { HandleMouseWheelEvent = false };
        readonly LegendPanel legend;
        readonly TextBlock tipText = new() { FontSize = 12 };
        readonly Border tip;

        BetChart? chart;
        BetSeriesPlot[] plots = Array.Empty<BetSeriesPlot>();
        bool attached;
        bool updatePending;
        TimeSpan updateDelay = UpdateInterval;
        Point? mouse;
        readonly StickyRange leftRange = new(), rightRange = new();
        /// <summary>How many times the plot had been drawn when the widths of its axes were last forgotten.</summary>
        int drawnBefore;
        /// <summary>The settings this listens to while it is on screen.</summary>
        UISettings? settings;

        Plot Plot => view.Plot;

        public BetChartControl()
        {
            // the axes follow the bets; without this the mouse can drag and zoom them
            view.UserInputProcessor.Disable();
            view.Menu = null;
            Plot.RenderManager.RenderActions.Insert(0, new StartOver());
            // taken off again until a chart needs it: hiding it still leaves it on the chart
            legend = Plot.ShowLegend(Edge.Top);
            Plot.Legend.Margin = new PixelPadding(0);
            Plot.Legend.Padding = new PixelPadding(4);
            Plot.Axes.Remove(legend);
            Plot.Axes.Title.Label.FontSize = 14;
            foreach (var axis in Plot.Axes.GetAxes())
            {
                axis.Label.FontSize = 12;
                axis.Label.Bold = false;
            }
            tip = new Border
            {
                Child = tipText,
                Padding = new Thickness(8, 4),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
                IsHitTestVisible = false,
                IsVisible = false
            };
            ClipToBounds = true;
            // a chart runs from left to right in every language
            FlowDirection = Avalonia.Media.FlowDirection.LeftToRight;
            ActualThemeVariantChanged += (_, _) => ApplyColours();
            // the language may have changed
            ResourcesChanged += (_, _) => ShowTexts();
            Children.Add(view);
            Children.Add(tip);
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == DataProperty)
                Show(Data);
            else if (change.Property == WinZoneProperty)
                ShowWinZone();
            else if (change.Property == TextElement.ForegroundProperty)
                ApplyColours();
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            attached = true;
            Watch(chart, true);
            settings = UISettings.Settings;
            if (settings != null)
                settings.PropertyChanged += OnSettingChanged;
            ShowVerticalLines();
            ApplyColours();
            Update();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            // the points outlive this control, so don't let them hold on to it
            Watch(chart, false);
            if (settings != null)
                settings.PropertyChanged -= OnSettingChanged;
            settings = null;
            attached = false;
            mouse = null;
        }

        void OnSettingChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(UISettings.ChartVerticalLines))
                return;
            ShowVerticalLines();
            view.Refresh();
        }

        void ShowVerticalLines()
        {
            lock (Plot.Sync)
                Plot.Grid.XAxisStyle.IsVisible = settings?.ChartVerticalLines ?? true;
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

        /// <summary>
        /// ScottPlot draws again right away when the ends of an axis changed, on top of the first try. On this
        /// see-through background that made everything heavier after a bet than on other redraws, so it flickered.
        /// </summary>
        sealed class StartOver : IRenderAction
        {
            // the view gives the plot a layer of its own, so this leaves the rest of the window alone
            public void Render(RenderPack rp) => rp.Canvas.Clear();
        }

        /// <summary>Fits the axes tightly again, for other points than before.</summary>
        void ForgetAxes()
        {
            leftRange.Reset();
            rightRange.Reset();
            ForgetWidths();
        }

        void ForgetWidths()
        {
            Plot.Axes.Left.MinimumSize = Plot.Axes.Right.MinimumSize = 0;
            drawnBefore = Plot.RenderManager.RenderCount;
        }

        /// <summary>Keeps the axes as wide as they have been, so the chart doesn't move sideways with the length of their numbers.</summary>
        void KeepWidths()
        {
            if (Plot.RenderManager.RenderCount == drawnBefore || Plot.LastRender.Layout.PanelSizes is not { } sizes)
                return;
            foreach (var axis in new IAxis[] { Plot.Axes.Left, Plot.Axes.Right })
                if (sizes.TryGetValue(axis, out float width))
                    axis.MinimumSize = Math.Max(axis.MinimumSize, width);
        }

        void OnPointsChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            // emptied, so whatever comes next is a new chart
            if (sender is RealTimeDataCollection { Count: 0 })
                lock (Plot.Sync)
                    ForgetAxes();
            if (updatePending)
                return;
            updatePending = true;
            DispatcherTimer.RunOnce(() =>
            {
                updatePending = false;
                if (attached)
                    Update();
            }, updateDelay, DispatcherPriority.Default);
        }

        void Show(BetChart? newChart)
        {
            Watch(chart, false);
            chart = newChart;
            Watch(chart, true);
            lock (Plot.Sync)
            {
                foreach (var plot in plots)
                    Plot.Remove(plot);
                plots = chart?.Series.Select(s => new BetSeriesPlot(s, chart.YLog && !s.RightAxis)).ToArray() ?? Array.Empty<BetSeriesPlot>();
                foreach (var plot in plots)
                {
                    plot.Axes.XAxis = Plot.Axes.Bottom;
                    plot.Axes.YAxis = plot.Series.RightAxis ? Plot.Axes.Right : Plot.Axes.Left;
                    Plot.PlottableList.Add(plot);
                }
                ForgetAxes();
                if (chart != null)
                    SetUpAxes(chart);
            }
            Update();
        }

        protected override void OnSizeChanged(SizeChangedEventArgs e)
        {
            base.OnSizeChanged(e);
            lock (Plot.Sync)
                FitLegend(e.NewSize.Width);
        }

        /// <summary>Makes room for every row of the legend. By itself it only gets room for one, and the rest is cut off.</summary>
        void FitLegend(double width)
        {
            if (width <= 0)
                return;
            // the legend is as wide as the plot, without the axes beside it
            double plot = Plot.LastRender.DataRect.Width;
            width = Math.Max(50, Math.Min(width - AxesWidth, plot > 0 ? plot : width));
            using var paint = Paint.NewDisposablePaint();
            legend.Padding = new PixelPadding(0);
            float rows = Plot.Legend.GetLayout(new ScottPlot.PixelSize((float)width, float.MaxValue), paint).LegendRect.Height;
            legend.Padding = new PixelPadding(0, 0, Math.Max(0, rows - legend.Measure(paint)), 0);
        }

        /// <summary>About what the axes on both sides take, for before they have been drawn.</summary>
        const double AxesWidth = 120;

        void ShowTexts()
        {
            if (chart == null)
                return;
            lock (Plot.Sync)
            {
                ForgetWidths();
                SetUpAxes(chart);
            }
            view.Refresh();
        }

        /// <summary>The font charts have by default, before any language changes it.</summary>
        static readonly string standardFont = Fonts.Default;

        /// <summary>
        /// Unlike the rest of the app, a chart doesn't look for another font when its own lacks a character,
        /// so a language such as Chinese needs one that has them.
        /// </summary>
        void ChooseFont(BetChart chart)
        {
            var texts = string.Concat(plots.Select(p => p.Series.NameText)
                .Concat(new[] { chart.Title, chart.XTitle, chart.YTitle, chart.RightTitle, chart.XFormat }.OfType<string>().Select(key => Loc.Text(key))));
            var standard = Fonts.GetTypeface(standardFont, false, false);
            char missing = texts.FirstOrDefault(c => !char.IsControl(c) && !char.IsWhiteSpace(c) && c != '\u200C' && standard.GetGlyph(c) == 0);
            // by language: Chinese and Japanese fonts share characters, but not all of them
            var font = missing == default ? standardFont
                : SKFontManager.Default.MatchCharacter(null, new[] { Loc.Language }, missing)?.FamilyName ?? standardFont;
            Plot.Font.Set(font);
            Plot.Legend.FontName = font;
            // for every chart at once, but they all have the same language
            LabelStyle.RTLSupport = ChartText.NeedsShaping(texts);
        }

        void SetUpAxes(BetChart chart)
        {
            ChooseFont(chart);
            Plot.Title(chart.Title == null ? "" : TextOf(chart.Title));
            Plot.Axes.Title.IsVisible = !string.IsNullOrEmpty(chart.Title);
            Plot.Axes.Remove(legend);
            if (AllowLegend && (plots.Length > 1 || chart.RightTitle != null))
            {
                Plot.Axes.AddPanel(legend);
                FitLegend(Bounds.Width);
            }

            // with nothing on the left axis its numbers mean nothing
            bool onlyRight = plots.Length > 0 && plots.All(p => p.Series.RightAxis);
            bool anyRight = plots.Any(p => p.Series.RightAxis);
            Plot.Axes.Bottom.Label.Text = TextOf(chart.XTitle);
            Plot.Axes.Left.Label.Text = onlyRight ? "" : TextOf(chart.YTitle);
            Plot.Axes.Right.Label.Text = anyRight && chart.RightTitle != null ? TextOf(chart.RightTitle) : "";
            Plot.Axes.Bottom.TickGenerator = Ticks(Loc.Text(chart.XFormat), wholeOnly: true);
            Plot.Axes.Left.TickGenerator = onlyRight ? new EmptyTickGenerator()
                : chart.YLog ? LogTicks(Plot.Axes.Left.Max, chart.YFormat) : Ticks(chart.YFormat);
            Plot.Axes.Right.TickGenerator = anyRight ? Ticks(chart.RightFormat) : new EmptyTickGenerator();
            Plot.Grid.YAxis = onlyRight ? Plot.Axes.Right : Plot.Axes.Left;
        }

        static ITickGenerator Ticks(string format, bool wholeOnly = false) => new NumericAutomatic
        {
            IntegerTicksOnly = wholeOnly,
            LabelFormatter = value => ChartText.ForPlot(Format(value, format))
        };

        static ITickGenerator LogTicks(double end, string format)
        {
            var ticks = new NumericManual();
            foreach (double count in LogScale.Ticks(end))
                ticks.AddMajor(LogScale.Position(count), ChartText.ForPlot(Format(count, format)));
            return ticks;
        }

        static string TextOf(string key) => ChartText.ForPlot(Loc.Text(key));

        static string Format(double value, string format)
        {
            var text = value.ToString(format);
            // what is left of a tiny rounding error around zero
            return text == "-0" ? "0" : text;
        }

        /// <summary>Shows the points as they are now.</summary>
        void Update()
        {
            var timer = Stopwatch.StartNew();
            lock (Plot.Sync)
            {
                foreach (var plot in plots)
                    plot.SetPoints(plot.Series.Points.ToArray());
                FitToPoints();
                KeepWidths();
            }
            view.Refresh();
            ShowTip();
            // copying a very long chart takes a while; leave time for the rest of the app
            updateDelay = TimeSpan.FromTicks(Math.Max(UpdateInterval.Ticks, timer.Elapsed.Ticks * 10));
        }

        /// <summary>Ends the bottom axis at the first and last bet, and fits the others to the values.</summary>
        void FitToPoints()
        {
            if (chart == null)
                return;
            double? min = chart.XMin, max = chart.XMax;
            if (min == null && max == null)
                foreach (var points in plots.Select(p => p.Points).Where(p => p.Length > 0))
                {
                    min = Math.Min(min ?? double.MaxValue, points[0].Bet);
                    max = Math.Max(max ?? double.MinValue, points[^1].Bet);
                }
            if (chart.XWholeSteps)
            {
                (min, max, double step) = BetChart.WholeSteps(min ?? 0, max ?? 0);
                Plot.Axes.Bottom.TickGenerator = new NumericFixedInterval(step) { LabelFormatter = value => ChartText.ForPlot(Format(value, Loc.Text(chart.XFormat))) };
            }
            else if (min == max)
                (min, max) = min == null ? (0, 1) : (min - 0.5, max + 0.5);
            Plot.Axes.SetLimitsX(min ?? 0, max ?? 1);

            var left = FitValues(plots.Where(p => !p.Series.RightAxis), leftRange, chart.YMin, chart.YMax);
            var right = FitValues(plots.Where(p => p.Series.RightAxis), rightRange, null, null);
            Plot.Axes.SetLimitsY(left.Min, left.Max, Plot.Axes.Left);
            if (chart.YLog)
                Plot.Axes.Left.TickGenerator = LogTicks(left.Max, chart.YFormat);
            Plot.Axes.SetLimitsY(right.Min, right.Max, Plot.Axes.Right);
        }

        static (double Min, double Max) FitValues(IEnumerable<BetSeriesPlot> plots, StickyRange range, double? min, double? max)
        {
            double low = double.MaxValue, high = double.MinValue;
            bool filled = false;
            foreach (var plot in plots)
                if (plot.ValueRange is var (from, to))
                {
                    low = Math.Min(low, from);
                    high = Math.Max(high, to);
                    filled |= plot.IsFilled;
                }
            if (low > high)
                (low, high) = (0, 1);
            else if (low == high)
                // a line that never changes, such as a flat bet, goes in the middle
                (low, high) = low == 0 ? (0, 1) : (Math.Min(0, low * 2), Math.Max(0, low * 2));
            else
                // bars and areas stand on zero, without a gap under them
                (low, high) = range.Fit(low, high, filled);
            low = min ?? low;
            high = max ?? high;
            return (low, high > low ? high : low + 1);
        }

        void ShowWinZone()
        {
            lock (Plot.Sync)
            {
                Plot.Remove<HorizontalSpan>();
                if (WinZone is { } zone)
                {
                    var span = Plot.Add.HorizontalSpan(zone.From, zone.To);
                    span.FillStyle.Color = ToPlot(Colors.Green).WithAlpha(0.16);
                    span.LineStyle.Width = 0;
                }
            }
            view.Refresh();
        }

        #region Colours

        static ScottPlot.Color ToPlot(Avalonia.Media.Color colour) => new(colour.R, colour.G, colour.B, colour.A);

        Avalonia.Media.Color TextColour => GetValue(TextElement.ForegroundProperty) is ISolidColorBrush brush
            ? brush.Color
            : ActualThemeVariant == ThemeVariant.Dark ? Colors.White : Colors.Black;

        /// <summary>Follows the colours of the app, which can change while it runs.</summary>
        void ApplyColours()
        {
            if (!attached)
                return;
            var text = ToPlot(TextColour);
            lock (Plot.Sync)
            {
                Plot.FigureBackground.Color = ScottPlot.Colors.Transparent;
                Plot.DataBackground.Color = ScottPlot.Colors.Transparent;
                Plot.Axes.Color(text);
                Plot.Axes.Title.Label.ForeColor = text;
                Plot.Grid.MajorLineColor = text.WithAlpha(0.12);
                Plot.Legend.FontColor = text;
                Plot.Legend.BackgroundColor = ScottPlot.Colors.Transparent;
                Plot.Legend.OutlineWidth = 0;
                Plot.Legend.ShadowColor = ScottPlot.Colors.Transparent;
            }
            view.Refresh();
            // later: the background behind the chart may not have changed yet
            Dispatcher.UIThread.Post(ShowTip);
        }

        #endregion

        #region Tooltip

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            mouse = e.GetPosition(this);
            ShowTip();
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            base.OnPointerExited(e);
            mouse = null;
            ShowTip();
        }

        void ShowTip()
        {
            var text = mouse is { } at ? TipAt(at) : null;
            tip.IsVisible = text != null;
            if (text == null)
                return;
            tipText.Text = text;
            tip.Background = ChartImage.BackgroundOf(this);
            tip.BorderBrush = new SolidColorBrush(TextColour, 0.4);
            // beside the mouse, on whichever side there is room
            tip.Margin = default;
            tip.Measure(Size.Infinity);
            var size = tip.DesiredSize;
            double x = mouse!.Value.X + 14, y = mouse.Value.Y + 14;
            if (x + size.Width > Bounds.Width)
                x = Math.Max(0, mouse.Value.X - size.Width - 6);
            if (y + size.Height > Bounds.Height)
                y = Math.Max(0, mouse.Value.Y - size.Height - 6);
            tip.Margin = new Thickness(x, y, 0, 0);
        }

        /// <summary>The values of the bet closest to the mouse, or null when there is none close by.</summary>
        internal string? TipAt(Point at)
        {
            var area = Plot.LastRender.DataRect;
            if (chart == null || area.Width <= 0 || !area.Contains((float)at.X, (float)at.Y))
                return null;
            double x = Plot.Axes.Bottom.GetCoordinate((float)at.X, area);
            var nearest = plots.Select(p => p.Nearest(x)).OfType<SimpleDataPoint>().MinBy(p => Math.Abs(p.Argument - x));
            if (nearest == null)
                return null;
            // half a bet, for the middle of a wide bar
            double reach = Math.Max(0.5, TipReach * (Plot.Axes.Bottom.Max - Plot.Axes.Bottom.Min) / area.Width);
            if (Math.Abs(nearest.Argument - x) > reach)
                return null;

            var lines = new List<string> { $"{Loc.Text(chart.XTitle)} {nearest.Bet.ToString(Loc.Text(chart.XFormat))}" };
            foreach (var plot in plots)
            {
                // by bet: where two bars meet, both have a point in the same place
                var point = plot.Nearest(nearest.Bet);
                // both halves of a bar chart have every bet; only one of them shows there
                if (point == null || point.Bet != nearest.Bet
                    || plot.Series.Kind == BetSeriesKind.AboveZero && point.Value < 0
                    || plot.Series.Kind == BetSeriesKind.BelowZero && point.Value > 0)
                    continue;
                var format = plot.Series.RightAxis ? chart.RightFormat : chart.YFormat;
                lines.Add($"{plot.Series.NameText}: {Format(point.Shown, format)}");
            }
            return string.Join("\n", lines);
        }

        #endregion

        /// <summary>Draws the chart as it looks now into a PNG, on the background it has on screen.</summary>
        internal byte[] ToPng()
        {
            int width = (int)Math.Ceiling(Bounds.Width), height = (int)Math.Ceiling(Bounds.Height);
            if (width < 1 || height < 1)
                throw new InvalidOperationException("The chart is not visible.");
            lock (Plot.Sync)
            {
                var background = Plot.FigureBackground.Color;
                Plot.FigureBackground.Color = ToPlot(ChartImage.BackgroundOf(this).Color);
                try
                {
                    return Plot.GetImageBytes(width, height, ImageFormat.Png);
                }
                finally
                {
                    Plot.FigureBackground.Color = background;
                }
            }
        }
    }
}
