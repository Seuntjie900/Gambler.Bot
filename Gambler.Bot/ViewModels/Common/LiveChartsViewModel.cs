using Avalonia.Media;
using Gambler.Bot.Classes;
using Gambler.Bot.Classes.Charts;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using ReactiveUI;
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
        StreakLengths,
        RollDistribution,
        BetSpeed,
        Combined
    }

    /// <summary>A line the user can show or hide on the combined chart.</summary>
    public class CombinedSeries : ReactiveObject
    {
        internal IReadOnlyList<BetSeries> Series { get; }
        /// <summary>What it is called in the settings, in every language.</summary>
        public string Name { get; }
        /// <summary>What the user sees: a text under "Localization.Charts".</summary>
        public string TextKey => Name.Replace(" size", "Size").Replace(" profit", "Profit");

        bool isShown;
        public bool IsShown { get => isShown; set => this.RaiseAndSetIfChanged(ref isShown, value); }

        internal CombinedSeries(string name, bool isShown, params BetSeries[] series)
        {
            Name = name;
            Series = series;
            this.isShown = isShown;
        }
    }

    public class LiveChartOption
    {
        public LiveChartType Type { get; }
        /// <summary>The key of its name in the texts of <see cref="Loc"/>.</summary>
        public string TextKey => "Charts.Type." + Type;
        public LiveChartOption(LiveChartType type) { Type = type; }
        public override string ToString() => Type.ToString();
    }

    /// <summary>
    /// Holds the data for every live chart and exposes the selected one.
    /// All charts are updated on every bet so switching between them keeps their history.
    /// </summary>
    public class LiveChartsViewModel : ViewModelBase
    {
        /// <summary>Bets used for the rolling win rate.</summary>
        public const int WinRateWindow = 100;
        /// <summary>Bets used for the rolling bet speed.</summary>
        public const int SpeedWindow = 50;
        const int RollBins = 100;

        public static IReadOnlyList<LiveChartOption> ChartOptions { get; } = new[]
        {
            new LiveChartOption(LiveChartType.Profit),
            new LiveChartOption(LiveChartType.BetSize),
            new LiveChartOption(LiveChartType.Drawdown),
            new LiveChartOption(LiveChartType.ExpectedProfit),
            new LiveChartOption(LiveChartType.WinRate),
            new LiveChartOption(LiveChartType.StreakTimeline),
            new LiveChartOption(LiveChartType.StreakLengths),
            new LiveChartOption(LiveChartType.RollDistribution),
            new LiveChartOption(LiveChartType.BetSpeed),
            new LiveChartOption(LiveChartType.Combined),
        };

        // Data collections, one per plotted line.
        readonly RealTimeDataCollection profitPoints = new();
        readonly RealTimeDataCollection betSizePoints = new();
        readonly RealTimeDataCollection drawdownPoints = new();
        readonly RealTimeDataCollection actualProfitPoints = new();
        readonly RealTimeDataCollection expectedProfitPoints = new();
        readonly RealTimeDataCollection winRatePoints = new();
        readonly RealTimeDataCollection expectedWinRatePoints = new();
        readonly RealTimeDataCollection streakPoints = new();
        readonly RealTimeDataCollection speedPoints = new();
        readonly RealTimeDataCollection rollBins = new();
        readonly long[] rollCounts = new long[RollBins];
        readonly StreakLengthChart streakLengths = new();
        /// <summary>How often each finished streak happened, by length. Losing streaks are negative.</summary>
        readonly Dictionary<long, long> streakCounts = new();

        /// <summary>Points not on the charts yet, in <see cref="AllCollections"/> order. They collect here while
        /// frozen, so the charts have nothing to draw until they resume.</summary>
        readonly List<SimpleDataPoint>[] pending = NewBuffers();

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

        readonly Dictionary<LiveChartType, BetChart> charts;

        /// <summary>True for the chart next to the bot (trimmed to the chart bet setting, can freeze);
        /// false for a chart of stored bets.</summary>
        public bool IsLive { get; }

        public LiveChartsViewModel(Microsoft.Extensions.Logging.ILogger logger, bool isLive = true) : base(logger)
        {
            IsLive = isLive;
            ResetCommand = ReactiveCommand.Create(Reset);
            FreezeCommand = ReactiveCommand.Create(ToggleFreeze);

            ShowRolls();

            charts = new Dictionary<LiveChartType, BetChart>
            {
                [LiveChartType.Profit] = Chart("Charts.Profit",
                    new BetSeries("Charts.Profit", profitPoints, Colors.SteelBlue, ColourByWin: true, ShowPoints: isLive)),
                [LiveChartType.BetSize] = Chart("Charts.Amount",
                    new BetSeries("Charts.BetSize", betSizePoints, Colors.Orange)),
                [LiveChartType.Drawdown] = Chart("Charts.Profit",
                    new BetSeries("Charts.Drawdown", drawdownPoints, Colors.IndianRed, BetSeriesKind.Area)),
                [LiveChartType.ExpectedProfit] = Chart("Charts.Profit",
                    new BetSeries("Charts.ActualProfit", actualProfitPoints, Colors.SteelBlue),
                    new BetSeries("Charts.ExpectedProfit", expectedProfitPoints, Colors.Gray, Dashed: true)),
                [LiveChartType.WinRate] = Chart("Charts.WinPercent",
                    new BetSeries("Charts.WinRate", winRatePoints, Colors.MediumSeaGreen) { NameArgument = WinRateWindow },
                    new BetSeries("Charts.ExpectedWinRate", expectedWinRatePoints, Colors.Gray, Dashed: true)) with { YMin = 0, YMax = 100 },
                // losses are negative to draw them downwards, but read as a plain count
                [LiveChartType.StreakTimeline] = Chart("Charts.Streak",
                    StreakBars(1)) with { YFormat = "0;0" },
                [LiveChartType.StreakLengths] = streakLengths.Chart,
                [LiveChartType.RollDistribution] = Chart("Charts.Rolls",
                    new BetSeries("Charts.Rolls", rollBins, Colors.SteelBlue, BetSeriesKind.Bars)) with { XTitle = "Charts.Roll", XMin = 0, XMax = RollBins, YMin = 0 },
                [LiveChartType.BetSpeed] = Chart("Charts.BetsPerSecond",
                    new BetSeries("Charts.Speed", speedPoints, Colors.MediumPurple) { NameArgument = SpeedWindow }) with { YMin = 0 },
            };

            // Everything counted per bet: amounts on the left, streaks on the right. The roll distribution counts
            // per roll, and win rate and bet speed have units that fit neither axis.
            var shown = (UISettings.Settings.CombinedChartSeries ?? "").Split(',');
            CombinedChoices = new[]
            {
                // first, to draw it behind the rest
                Choice("Streak", StreakBars(0.25)),
                Choice("Drawdown", new BetSeries("Charts.Drawdown", drawdownPoints, Colors.SteelBlue, BetSeriesKind.Area)),
                Choice("Expected profit", new BetSeries("Charts.ExpectedProfit", expectedProfitPoints, Colors.Gray, Dashed: true)),
                Choice("Bet size", new BetSeries("Charts.BetSize", betSizePoints, Colors.Orange)),
                // last, to draw it on top
                Choice("Profit", new BetSeries("Charts.Profit", profitPoints, Colors.Green, ColourByWin: true, ShowPoints: isLive)),
            };
            CombinedSeries Choice(string name, params BetSeries[] series) => new(name, shown.Contains(name), series);
            foreach (var choice in CombinedChoices)
                choice.PropertyChanged += (_, _) => CombinedChoiceChanged();

            var saved = isLive ? ChartOptions.FirstOrDefault(o => o.Type.ToString() == UISettings.Settings.SelectedLiveChart) : null;
            SelectedChart = saved ?? ChartOptions[0];
        }

        /// <summary>Winning streaks as green bars up, losing streaks as red bars down.</summary>
        BetSeries[] StreakBars(double opacity) => new[]
        {
            new BetSeries("Charts.WinningStreak", streakPoints, Colors.Green, BetSeriesKind.AboveZero, RightAxis: opacity < 1, FillOpacity: opacity),
            new BetSeries("Charts.LosingStreak", streakPoints, Colors.Red, BetSeriesKind.BelowZero, RightAxis: opacity < 1, FillOpacity: opacity)
        };

        static BetChart Chart(string yTitle, params BetSeries[] series) => new(null, series, yTitle);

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
                UpdateChart();
                UpdateWinZone();
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(IsCombined));
                this.RaisePropertyChanged(nameof(IsStreakLengths));
            }
        }

        void UpdateChart()
        {
            Current = (IsCombined ? CombinedChart() : charts[selectedChart.Type]) with
            {
                Title = selectedChart.TextKey,
                YLog = IsStreakLengths && StreakLengthsLog
            };
            this.RaisePropertyChanged(nameof(Current));
        }

        /// <summary>True while the combined chart is selected.</summary>
        public bool IsCombined => selectedChart?.Type == LiveChartType.Combined;

        /// <summary>True while the streak lengths are selected.</summary>
        public bool IsStreakLengths => selectedChart?.Type == LiveChartType.StreakLengths;

        bool streakLengthsLog = UISettings.Settings.StreakLengthsLog;
        /// <summary>Counts the streak lengths on a log scale.</summary>
        public bool StreakLengthsLog
        {
            get => streakLengthsLog;
            set
            {
                if (streakLengthsLog == value)
                    return;
                streakLengthsLog = value;
                UISettings.Settings.StreakLengthsLog = value;
                this.RaisePropertyChanged();
                if (IsStreakLengths)
                    UpdateChart();
            }
        }

        /// <summary>The lines the combined chart can show.</summary>
        public IReadOnlyList<CombinedSeries> CombinedChoices { get; }

        BetChart CombinedChart() =>
            Chart("Charts.Amount", CombinedChoices.Where(c => c.IsShown).SelectMany(c => c.Series).ToArray())
                with { RightTitle = "Charts.Streak", RightFormat = "0;0" };

        void CombinedChoiceChanged()
        {
            if (IsLive)
                UISettings.Settings.CombinedChartSeries = string.Join(",", CombinedChoices.Where(c => c.IsShown).Select(c => c.Name));
            if (IsCombined)
                UpdateChart();
        }

        /// <summary>The selected chart.</summary>
        public BetChart Current { get; private set; }
        /// <summary>Where the last dice roll shown on the charts wins.</summary>
        WinZone shownZone;
        /// <summary>Where a dice roll wins. Only set on the roll distribution.</summary>
        public WinZone WinZone { get; private set; }

        bool enabled = true;
        /// <summary>False while frozen: bets are still recorded, but only shown once this is true again.</summary>
        public bool Enabled
        {
            get => enabled;
            set
            {
                if (enabled == value)
                    return;
                enabled = value;
                if (enabled)
                {
                    ShowPending();
                    ShowRolls();
                    ShowStreakLengths();
                    ShowZone();
                }
                this.RaisePropertyChanged();
            }
        }

        public ICommand ResetCommand { get; }
        public ICommand FreezeCommand { get; }

        #endregion

        /// <summary>Moves the win zone to where the last dice bet wins.</summary>
        void ShowZone()
        {
            shownZone = null;
            if (lastChance >= 0)
            {
                double max = (double)(lastMaxRoll > 0 ? lastMaxRoll : 99.99m);
                double chance = (double)lastChance;
                shownZone = lastHigh ? new WinZone(max - chance, max) : new WinZone(0, chance);
            }
            UpdateWinZone();
        }

        void UpdateWinZone()
        {
            var zone = selectedChart?.Type == LiveChartType.RollDistribution ? shownZone : null;
            if (zone == WinZone)
                return;
            WinZone = zone;
            this.RaisePropertyChanged(nameof(WinZone));
        }

        /// <summary>Puts the roll counts on the chart.</summary>
        void ShowRolls()
        {
            rollBins.Clear();
            rollBins.AddRange(rollCounts.Select((count, i) => new SimpleDataPoint(i, count, false)).ToList());
        }

        /// <summary>Puts the streak counts on the chart.</summary>
        void ShowStreakLengths() => streakLengths.Show(StreakLengthChart.Bars.From(streakCounts));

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

        /// <summary>Adds a finished bet to every chart, or while frozen, keeps it for when they resume.
        /// Safe to call from any thread.</summary>
        /// <param name="maxRoll">The site's dice max roll, used to shade the win zone on the roll distribution.</param>
        public void AddBet(Bet bet, decimal? maxRoll = null)
        {
            if (bet == null)
                return;
            if (UiThread.Redirect(() => AddBet(bet, maxRoll)))
                return;

            bool zoneChanged = Process(ChartBet.From(bet, clock.Elapsed.TotalSeconds), maxRoll, pending);
            if (!Enabled)
            {
                TrimPending();
                return;
            }
            ShowPending();
            if (zoneChanged)
                ShowZone();
        }

        /// <summary>Puts the pending points on the charts.</summary>
        void ShowPending()
        {
            var buffers = pending.ToArray();
            for (int i = 0; i < pending.Length; i++)
                pending[i] = new List<SimpleDataPoint>();
            buffers[7] = Bars(buffers[7]);
            Flush(buffers);
            Trim();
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
            if (buffers[0].Count < bets.Count)
                ColourByDirection(buffers[0]);
            buffers[7] = Bars(buffers[7]);
            Flush(buffers);
            ShowRolls();
            ShowStreakLengths();
            ShowZone();
        }

        RealTimeDataCollection[] AllCollections => new[]
        {
            profitPoints, betSizePoints, drawdownPoints, actualProfitPoints, expectedProfitPoints,
            winRatePoints, expectedWinRatePoints, streakPoints, speedPoints
        };

        static List<SimpleDataPoint>[] NewBuffers() =>
            Enumerable.Range(0, 9).Select(_ => new List<SimpleDataPoint>()).ToArray();

        void Flush(List<SimpleDataPoint>[] buffers)
        {
            var collections = AllCollections;
            for (int i = 0; i < collections.Length; i++)
                if (buffers[i].Count > 0)
                    collections[i].AddRange(buffers[i]);
        }

        /// <summary>
        /// Updates the running state with one bet and adds its points to <paramref name="output"/>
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

            if (currentStreak != 0 && win != currentStreak > 0)
            {
                streakCounts[currentStreak] = streakCounts.GetValueOrDefault(currentStreak) + 1;
                if (IsLive && Enabled)
                    ShowStreakLengths();
            }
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
                rollCounts[bin]++;
                if (IsLive && Enabled)
                    rollBins[bin] = new SimpleDataPoint(bin, rollCounts[bin], false);

                zoneChanged = bet.Chance != lastChance || bet.High != lastHigh || (maxRoll ?? lastMaxRoll) != lastMaxRoll;
                lastChance = bet.Chance;
                lastHigh = bet.High;
                if (maxRoll.HasValue)
                    lastMaxRoll = maxRoll.Value;
            }

            recentTimes.Enqueue(bet.Seconds);
            while (recentTimes.Count > SpeedWindow)
                recentTimes.Dequeue();

            output[0].Add(new SimpleDataPoint(x, (double)profit, win));
            output[1].Add(new SimpleDataPoint(x, (double)bet.Amount, win));
            output[2].Add(new SimpleDataPoint(x, (double)(profit - peakProfit), win));
            output[3].Add(new SimpleDataPoint(x, (double)profit, win));
            output[4].Add(new SimpleDataPoint(x, (double)expectedProfit, win));
            output[5].Add(new SimpleDataPoint(x, 100.0 * recentWinCount / recentWins.Count, win));
            if (bet.IsDice)
                output[6].Add(new SimpleDataPoint(x, recentExpectedSum / recentExpectedWins.Count, win));
            output[7].Add(new SimpleDataPoint(x, currentStreak, win));
            if (recentTimes.Count > 1)
            {
                double span = bet.Seconds - recentTimes.Peek();
                if (span > 0)
                    output[8].Add(new SimpleDataPoint(x, (recentTimes.Count - 1) / span, win));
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

        /// <summary>
        /// Turns each streak into the top of a bar: a point on both sides of its bet, halfway to the next one.
        /// </summary>
        static List<SimpleDataPoint> Bars(List<SimpleDataPoint> points)
        {
            var bars = new List<SimpleDataPoint>(points.Count * 2);
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                double left = i > 0 ? (points[i - 1].Argument + p.Argument) / 2 : p.Argument - 0.5;
                double right = i < points.Count - 1 ? (p.Argument + points[i + 1].Argument) / 2 : p.Argument + 0.5;
                bars.Add(new SimpleDataPoint(left, p.Value, p.Win, p.Bet));
                bars.Add(new SimpleDataPoint(right, p.Value, p.Win, p.Bet));
            }
            return bars;
        }

        /// <summary>
        /// Colours a thinned line by whether it went up or down. Its points are many bets apart, so the last
        /// bet of a stretch says nothing about the stretch.
        /// </summary>
        internal static void ColourByDirection(List<SimpleDataPoint> points)
        {
            for (int i = 1; i < points.Count; i++)
                points[i].Win = points[i].Value >= points[i - 1].Value;
        }

        void Trim()
        {
            foreach (var points in AllCollections)
            {
                int remove = CountTooOld(points);
                if (remove > 0)
                    points.RemoveRangeAt(0, remove);
            }
        }

        /// <summary>Drops pending points that would be trimmed anyway, so a long freeze doesn't pile them up.</summary>
        void TrimPending()
        {
            foreach (var points in pending)
                points.RemoveRange(0, CountTooOld(points));
        }

        /// <summary>How many points at the start are from before the last bets the chart is set to show.</summary>
        int CountTooOld(IList<SimpleDataPoint> points)
        {
            int max = UISettings.Settings.ChartBets;
            if (!IsLive || max <= 0)
                return 0;
            double cutoff = betCount - 1 - max;
            int count = 0;
            while (count < points.Count && points[count].Bet <= cutoff)
                count++;
            return count;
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
            foreach (var points in pending)
                points.Clear();
            Array.Clear(rollCounts);
            ShowRolls();
            streakCounts.Clear();
            ShowStreakLengths();
            ShowZone();
        }

        void ToggleFreeze()
        {
            Enabled = !Enabled;
        }
    }
}
