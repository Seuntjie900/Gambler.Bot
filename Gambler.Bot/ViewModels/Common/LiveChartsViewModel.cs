using Avalonia.Threading;
using Gambler.Bot.Classes;
using Gambler.Bot.Classes.Charts;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.VisualElements;
using ReactiveUI;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Input;

namespace Gambler.Bot.ViewModels.Common
{
    public enum LiveChartType
    {
        Profit,
        BetSize,
        Drawdown,
        ExpectedProfit,
        WinRate,
        StreakTimeline,
        RollDistribution,
        BetSpeed
    }

    public class LiveChartOption
    {
        public LiveChartType Type { get; }
        public string Name { get; }
        public LiveChartOption(LiveChartType type, string name) { Type = type; Name = name; }
        public override string ToString() => Name;
    }

    /// <summary>
    /// Holds the data for every live chart and exposes the series, axes and sections of the selected one.
    /// All charts are updated on every bet so switching between them keeps their history.
    /// </summary>
    public class LiveChartsViewModel : ViewModelBase
    {
        /// <summary>Bets used for the rolling win rate.</summary>
        public const int WinRateWindow = 100;
        /// <summary>Bets used for the rolling bet speed.</summary>
        public const int SpeedWindow = 50;
        const int RollBins = 100;

        static readonly SolidColorPaint WinPaint = new SolidColorPaint(SKColors.Green);
        static readonly SolidColorPaint LossPaint = new SolidColorPaint(SKColors.Red);

        public static IReadOnlyList<LiveChartOption> ChartOptions { get; } = new[]
        {
            new LiveChartOption(LiveChartType.Profit, "Profit"),
            new LiveChartOption(LiveChartType.BetSize, "Bet size"),
            new LiveChartOption(LiveChartType.Drawdown, "Drawdown"),
            new LiveChartOption(LiveChartType.ExpectedProfit, "Actual vs expected profit"),
            new LiveChartOption(LiveChartType.WinRate, "Rolling win rate"),
            new LiveChartOption(LiveChartType.StreakTimeline, "Streak timeline"),
            new LiveChartOption(LiveChartType.RollDistribution, "Roll distribution (dice)"),
            new LiveChartOption(LiveChartType.BetSpeed, "Bet speed"),
        };

        // Data collections, one per plotted line.
        readonly RealTimeDataCollection profitPoints = new();
        readonly RealTimeDataCollection betSizePoints = new();
        readonly RealTimeDataCollection drawdownPoints = new();
        readonly RealTimeDataCollection actualProfitPoints = new();
        readonly RealTimeDataCollection expectedProfitPoints = new();
        readonly RealTimeDataCollection winRatePoints = new();
        readonly RealTimeDataCollection expectedWinRatePoints = new();
        readonly RealTimeDataCollection winStreakPoints = new();
        readonly RealTimeDataCollection lossStreakPoints = new();
        readonly RealTimeDataCollection speedPoints = new();
        readonly ObservablePoint[] rollBins;

        // Running state, kept up to date even while the chart is frozen.
        long betCount;
        decimal profit;
        decimal peakProfit;
        decimal expectedProfit;
        long currentStreak;
        readonly Queue<bool> recentWins = new();
        int recentWinCount;
        readonly Queue<double> recentExpectedWins = new();
        double recentExpectedSum;
        readonly Queue<double> recentTimes = new();
        readonly Stopwatch clock = Stopwatch.StartNew();
        decimal lastChance = -1;
        bool lastHigh;
        decimal lastMaxRoll = -1;

        readonly Dictionary<LiveChartType, ISeries[]> seriesByChart;

        /// <summary>True for the chart next to the bot (trimmed to the chart bet setting, can freeze);
        /// false for a chart of stored bets.</summary>
        public bool IsLive { get; }

        public LiveChartsViewModel(Microsoft.Extensions.Logging.ILogger logger, bool isLive = true) : base(logger)
        {
            IsLive = isLive;
            ResetCommand = ReactiveCommand.Create(Reset);
            FreezeCommand = ReactiveCommand.Create(ToggleFreeze);

            rollBins = Enumerable.Range(0, RollBins).Select(i => new ObservablePoint(i + 0.5, 0)).ToArray();

            var profitSeries = new LineSeries<SimpleDataPoint>
            {
                Name = "Profit",
                Values = profitPoints,
                Fill = null,
                Stroke = new SolidColorPaint(SKColors.LightBlue, 1),
                GeometrySize = isLive ? 3 : 0,
                LineSmoothness = 0,
            };
            profitSeries.PointMeasured += point =>
            {
                var paint = point.Model.Win ? WinPaint : LossPaint;
                point.Visual.Fill = paint;
                point.Visual.Stroke = paint;
            };

            seriesByChart = new Dictionary<LiveChartType, ISeries[]>
            {
                [LiveChartType.Profit] = new ISeries[] { profitSeries },
                [LiveChartType.BetSize] = new ISeries[]
                {
                    Line("Bet size", betSizePoints, SKColors.Orange)
                },
                [LiveChartType.Drawdown] = new ISeries[]
                {
                    new LineSeries<SimpleDataPoint>
                    {
                        Name = "Drawdown",
                        Values = drawdownPoints,
                        Fill = new SolidColorPaint(SKColors.IndianRed.WithAlpha(90)),
                        Stroke = new SolidColorPaint(SKColors.IndianRed, 1),
                        GeometrySize = 0,
                        LineSmoothness = 0,
                    }
                },
                [LiveChartType.ExpectedProfit] = new ISeries[]
                {
                    Line("Actual profit", actualProfitPoints, SKColors.LightBlue),
                    Line("Expected profit", expectedProfitPoints, SKColors.Gray, dashed: true)
                },
                [LiveChartType.WinRate] = new ISeries[]
                {
                    Line($"Win rate (last {WinRateWindow} bets)", winRatePoints, SKColors.MediumSeaGreen),
                    Line("Expected win rate", expectedWinRatePoints, SKColors.Gray, dashed: true)
                },
                [LiveChartType.StreakTimeline] = new ISeries[]
                {
                    new ColumnSeries<SimpleDataPoint>
                    {
                        Name = "Win streak",
                        Values = winStreakPoints,
                        Fill = WinPaint,
                        Padding = 0,
                        MaxBarWidth = double.MaxValue,
                    },
                    new ColumnSeries<SimpleDataPoint>
                    {
                        Name = "Loss streak",
                        Values = lossStreakPoints,
                        Fill = LossPaint,
                        Padding = 0,
                        MaxBarWidth = double.MaxValue,
                    }
                },
                [LiveChartType.RollDistribution] = new ISeries[]
                {
                    new ColumnSeries<ObservablePoint>
                    {
                        Name = "Rolls",
                        Values = rollBins,
                        Fill = new SolidColorPaint(SKColors.SteelBlue),
                        Padding = 1,
                        MaxBarWidth = double.MaxValue,
                    }
                },
                [LiveChartType.BetSpeed] = new ISeries[]
                {
                    Line($"Bets per second (last {SpeedWindow} bets)", speedPoints, SKColors.MediumPurple)
                },
            };

            var saved = isLive ? ChartOptions.FirstOrDefault(o => o.Type.ToString() == UISettings.Settings.SelectedLiveChart) : null;
            SelectedChart = saved ?? ChartOptions[0];
        }

        static LineSeries<SimpleDataPoint> Line(string name, RealTimeDataCollection values, SKColor color, bool dashed = false)
        {
            var stroke = new SolidColorPaint(color, dashed ? 1.5f : 1);
            if (dashed)
                stroke.PathEffect = new LiveChartsCore.SkiaSharpView.Painting.Effects.DashEffect(new float[] { 6, 4 });
            return new LineSeries<SimpleDataPoint>
            {
                Name = name,
                Values = values,
                Fill = null,
                Stroke = stroke,
                GeometrySize = 0,
                LineSmoothness = 0,
            };
        }

        #region Bindable state

        LiveChartOption selectedChart;
        public LiveChartOption SelectedChart
        {
            get => selectedChart;
            set
            {
                if (value == null || value == selectedChart)
                    return;
                selectedChart = value;
                if (IsLive)
                    UISettings.Settings.SelectedLiveChart = value.Type.ToString();
                Series = seriesByChart[value.Type];
                Title = new LabelVisual
                {
                    Text = value.Name,
                    TextSize = 25,
                    Padding = new LiveChartsCore.Drawing.Padding(15),
                    Paint = new SolidColorPaint(SKColors.DarkSlateGray)
                };
                XAxes = new[] { BuildXAxis(value.Type) };
                YAxes = new[] { BuildYAxis(value.Type) };
                UpdateSections();
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(Series));
                this.RaisePropertyChanged(nameof(Title));
                this.RaisePropertyChanged(nameof(XAxes));
                this.RaisePropertyChanged(nameof(YAxes));
                this.RaisePropertyChanged(nameof(LegendPosition));
            }
        }

        public ISeries[] Series { get; private set; }
        public LabelVisual Title { get; private set; }
        public Axis[] XAxes { get; private set; }
        public Axis[] YAxes { get; private set; }
        public RectangularSection[] Sections { get; private set; } = Array.Empty<RectangularSection>();

        public LiveChartsCore.Measure.LegendPosition LegendPosition =>
            Series != null && Series.Length > 1 ? LiveChartsCore.Measure.LegendPosition.Bottom : LiveChartsCore.Measure.LegendPosition.Hidden;

        bool enabled = true;
        public bool Enabled
        {
            get => enabled;
            set { enabled = value; this.RaisePropertyChanged(); }
        }

        string freezeText = "Freeze";
        public string FreezeText
        {
            get => freezeText;
            set { freezeText = value; this.RaisePropertyChanged(); }
        }

        public ICommand ResetCommand { get; }
        public ICommand FreezeCommand { get; }

        /// <summary>Raised on the UI thread after the chart's points change (a bet added, history loaded, reset).</summary>
        public event EventHandler DataChanged;

        #endregion

        static Axis BuildXAxis(LiveChartType type) => type == LiveChartType.RollDistribution
            ? new Axis { Name = "Roll", MinLimit = 0, MaxLimit = 100 }
            : new Axis { Name = "Bet" };

        static Axis BuildYAxis(LiveChartType type) => type switch
        {
            LiveChartType.WinRate => new Axis { Name = "Win %", MinLimit = 0, MaxLimit = 100 },
            LiveChartType.StreakTimeline => new Axis { Name = "Streak", Labeler = v => Math.Abs(v).ToString("0") },
            LiveChartType.RollDistribution => new Axis { Name = "Rolls", MinLimit = 0 },
            LiveChartType.BetSpeed => new Axis { Name = "Bets/s", MinLimit = 0 },
            LiveChartType.BetSize => new Axis { Name = "Amount" },
            _ => new Axis { Name = "Profit" },
        };

        void UpdateSections()
        {
            if (selectedChart?.Type != LiveChartType.RollDistribution || lastChance < 0)
            {
                if (Sections.Length != 0)
                {
                    Sections = Array.Empty<RectangularSection>();
                    this.RaisePropertyChanged(nameof(Sections));
                }
                return;
            }
            double max = (double)(lastMaxRoll > 0 ? lastMaxRoll : 99.99m);
            double chance = (double)lastChance;
            Sections = new[]
            {
                new RectangularSection
                {
                    Xi = lastHigh ? max - chance : 0,
                    Xj = lastHigh ? max : chance,
                    Fill = new SolidColorPaint(SKColors.Green.WithAlpha(40))
                }
            };
            this.RaisePropertyChanged(nameof(Sections));
        }

        /// <summary>
        /// The parts of a bet the charts use. <see cref="Seconds"/> is when the bet happened, in seconds,
        /// used only for bet speed: live bets use the time they arrived, stored bets their site timestamp.
        /// </summary>
        public readonly record struct ChartBet(
            decimal Profit, decimal Amount, bool Win, decimal Edge,
            bool IsDice, decimal Roll, decimal Chance, bool High, double Seconds)
        {
            public static ChartBet From(Bet bet, double seconds) => bet is DiceBet dice
                ? new ChartBet(bet.Profit, bet.TotalAmount, bet.IsWin, bet.Edge, true, dice.Roll, dice.Chance, dice.High, seconds)
                : new ChartBet(bet.Profit, bet.TotalAmount, bet.IsWin, bet.Edge, false, 0, 0, false, seconds);
        }

        /// <summary>Adds a finished bet to every chart. Safe to call from any thread.</summary>
        /// <param name="maxRoll">The site's dice max roll, used to shade the win zone on the roll distribution.</param>
        public void AddBet(Bet bet, decimal? maxRoll = null)
        {
            if (bet == null)
                return;
            if (!Dispatcher.UIThread.CheckAccess())
            {
                if (UISettings.Settings.AsyncUIUpdates)
                    Dispatcher.UIThread.Post(() => AddBet(bet, maxRoll));
                else
                    Dispatcher.UIThread.Invoke(() => AddBet(bet, maxRoll));
                return;
            }

            var buffers = NewBuffers();
            bool zoneChanged = Process(ChartBet.From(bet, clock.Elapsed.TotalSeconds), maxRoll, Enabled ? buffers : null);
            Flush(buffers);
            if (zoneChanged)
                UpdateSections();
            Trim();
            DataChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Replaces all chart data with the given bets, oldest first. Lines with more than
        /// <paramref name="maxPoints"/> points are thinned out, keeping each stretch's highest and lowest value.
        /// Must be called on the UI thread.
        /// </summary>
        public void LoadHistory(IReadOnlyList<ChartBet> bets, decimal? maxRoll, int maxPoints)
        {
            Reset();
            var buffers = NewBuffers();
            foreach (var bet in bets)
                Process(bet, maxRoll, buffers);
            for (int i = 0; i < buffers.Length; i++)
                buffers[i] = Downsample(buffers[i], maxPoints);
            Flush(buffers);
            UpdateSections();
            DataChanged?.Invoke(this, EventArgs.Empty);
        }

        RealTimeDataCollection[] AllCollections => new[]
        {
            profitPoints, betSizePoints, drawdownPoints, actualProfitPoints, expectedProfitPoints,
            winRatePoints, expectedWinRatePoints, winStreakPoints, lossStreakPoints, speedPoints
        };

        static List<SimpleDataPoint>[] NewBuffers() =>
            Enumerable.Range(0, 10).Select(_ => new List<SimpleDataPoint>()).ToArray();

        void Flush(List<SimpleDataPoint>[] buffers)
        {
            var collections = AllCollections;
            for (int i = 0; i < collections.Length; i++)
                if (buffers[i].Count > 0)
                    collections[i].AddRange(buffers[i]);
        }

        /// <summary>
        /// Updates the running state with one bet and, when <paramref name="output"/> is given, adds its points
        /// (in <see cref="AllCollections"/> order). Returns true when the dice win zone changed.
        /// </summary>
        bool Process(in ChartBet bet, decimal? maxRoll, List<SimpleDataPoint>[] output)
        {
            double x = betCount++;
            bool win = bet.Win;

            profit += bet.Profit;
            if (profit > peakProfit)
                peakProfit = profit;
            expectedProfit -= bet.Edge / 100m * bet.Amount;

            if (win)
                currentStreak = currentStreak > 0 ? currentStreak + 1 : 1;
            else
                currentStreak = currentStreak < 0 ? currentStreak - 1 : -1;

            recentWins.Enqueue(win);
            if (win) recentWinCount++;
            while (recentWins.Count > WinRateWindow)
                if (recentWins.Dequeue()) recentWinCount--;

            bool zoneChanged = false;
            if (bet.IsDice)
            {
                double chance = (double)bet.Chance;
                recentExpectedWins.Enqueue(chance);
                recentExpectedSum += chance;
                while (recentExpectedWins.Count > WinRateWindow)
                    recentExpectedSum -= recentExpectedWins.Dequeue();

                int bin = Math.Clamp((int)Math.Floor((double)bet.Roll), 0, RollBins - 1);
                rollBins[bin].Y = (rollBins[bin].Y ?? 0) + 1;

                zoneChanged = bet.Chance != lastChance || bet.High != lastHigh || (maxRoll ?? lastMaxRoll) != lastMaxRoll;
                lastChance = bet.Chance;
                lastHigh = bet.High;
                if (maxRoll.HasValue)
                    lastMaxRoll = maxRoll.Value;
            }

            recentTimes.Enqueue(bet.Seconds);
            while (recentTimes.Count > SpeedWindow)
                recentTimes.Dequeue();

            if (output == null)
                return zoneChanged;

            output[0].Add(new SimpleDataPoint(x, (double)profit, win));
            output[1].Add(new SimpleDataPoint(x, (double)bet.Amount, win));
            output[2].Add(new SimpleDataPoint(x, (double)(profit - peakProfit), win));
            output[3].Add(new SimpleDataPoint(x, (double)profit, win));
            output[4].Add(new SimpleDataPoint(x, (double)expectedProfit, win));
            output[5].Add(new SimpleDataPoint(x, 100.0 * recentWinCount / recentWins.Count, win));
            if (bet.IsDice)
                output[6].Add(new SimpleDataPoint(x, recentExpectedSum / recentExpectedWins.Count, win));
            if (currentStreak > 0)
                output[7].Add(new SimpleDataPoint(x, currentStreak, true));
            else
                output[8].Add(new SimpleDataPoint(x, currentStreak, false));
            if (recentTimes.Count > 1)
            {
                double span = bet.Seconds - recentTimes.Peek();
                if (span > 0)
                    output[9].Add(new SimpleDataPoint(x, (recentTimes.Count - 1) / span, win));
            }
            return zoneChanged;
        }

        /// <summary>
        /// Thins a line to at most <paramref name="maxPoints"/> points by splitting it into equal stretches
        /// and keeping the lowest and highest point of each, in order, so spikes stay visible.
        /// </summary>
        internal static List<SimpleDataPoint> Downsample(List<SimpleDataPoint> points, int maxPoints)
        {
            if (maxPoints < 2 || points.Count <= maxPoints)
                return points;
            int buckets = maxPoints / 2;
            double size = (double)points.Count / buckets;
            var result = new List<SimpleDataPoint>(buckets * 2);
            for (int b = 0; b < buckets; b++)
            {
                int from = (int)(b * size);
                int to = Math.Min(points.Count, (int)((b + 1) * size));
                if (from >= to)
                    continue;
                int min = from, max = from;
                for (int i = from + 1; i < to; i++)
                {
                    if (points[i].Value < points[min].Value) min = i;
                    if (points[i].Value > points[max].Value) max = i;
                }
                if (min == max)
                    result.Add(points[min]);
                else
                {
                    result.Add(points[Math.Min(min, max)]);
                    result.Add(points[Math.Max(min, max)]);
                }
            }
            return result;
        }

        void Trim()
        {
            if (!IsLive)
                return;
            int max = UISettings.Settings.ChartBets;
            if (max <= 0)
                return;
            double cutoff = betCount - 1 - max;
            foreach (var points in AllCollections)
            {
                int remove = 0;
                while (remove < points.Count && points[remove].Argument <= cutoff)
                    remove++;
                if (remove > 0)
                    points.RemoveRangeAt(0, remove);
            }
        }

        public void Reset()
        {
            betCount = 0;
            profit = peakProfit = expectedProfit = 0;
            currentStreak = 0;
            recentWins.Clear();
            recentWinCount = 0;
            recentExpectedWins.Clear();
            recentExpectedSum = 0;
            recentTimes.Clear();
            lastChance = -1;
            lastMaxRoll = -1;
            foreach (var points in AllCollections)
                points.Clear();
            foreach (var bin in rollBins)
                bin.Y = 0;
            UpdateSections();
            DataChanged?.Invoke(this, EventArgs.Empty);
        }

        void ToggleFreeze()
        {
            Enabled = !Enabled;
            FreezeText = Enabled ? "Freeze" : "Resume";
        }
    }
}
