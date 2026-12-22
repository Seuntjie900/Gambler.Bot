using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Helpers;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView.Painting;
using ReactiveUI;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Input;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.Kernel;

namespace Gambler.Bot.ViewModels.Common
{
    public class SessionStatsViewModel : ViewModelBase
    {
        public event EventHandler OnResetStats;
        private SessionStats _sessionStats;

        public SessionStats Stats
        {
            get { return _sessionStats; }
            set { _sessionStats = value; this.RaisePropertyChanged(); }
        }

        public IReadOnlyList<StreakLengthRow> StreakRows { get; set; } = new List<StreakLengthRow>();

        // The streak chart keeps one pair of series and one axis and only swaps their values.
        // Building new series, paints and axes made the chart start over every time a streak ended.
        readonly ColumnSeries<BarPoint> winsSeries = new()
        {
            Values = new List<BarPoint>(),
            Name = "Wins",
            Fill = new SolidColorPaint(SKColors.Green),
            AnimationsSpeed = TimeSpan.Zero
        };
        readonly ColumnSeries<BarPoint> lossesSeries = new()
        {
            Values = new List<BarPoint>(),
            Name = "Losses",
            Fill = new SolidColorPaint(SKColors.Red),
            AnimationsSpeed = TimeSpan.Zero
        };
        readonly Axis streakAxis = new() { Labels = new List<string>() };

        public ISeries[] StreakSeries { get; }

        public Axis[] StreakAxes { get; }

        public string name { get; set; }

        public SessionStatsViewModel(Microsoft.Extensions.Logging.ILogger logger) : base(logger)
        {
            name = Guid.NewGuid().ToString();
            ResetStatsCommand = ReactiveCommand.Create(ResetStats);
            StreakSeries = new ISeries[] { winsSeries, lossesSeries };
            StreakAxes = new[] { streakAxis };
        }

        private long _lastStreakVersion = long.MinValue;

        /// <summary>
        /// Shows the stats. Called on the betting thread: the copy and the streak figures are made
        /// there, and the screen update is posted, so the bot never waits for the stats panel.
        /// </summary>
        public void StatsUpdated(SessionStats stats)
        {
            SessionStats copy = CopyHelper.CreateCopy(stats);
            StreakView streaks = null;
            if (copy.NumStreaks != _lastStreakVersion)
            {
                _lastStreakVersion = copy.NumStreaks;
                streaks = StreakView.From(copy.Streaks);
            }

            void Show()
            {
                Stats = copy;
                if (streaks != null)
                    ShowStreaks(streaks);
            }
            if (!Gambler.Bot.Classes.UiThread.RedirectPosted(Show))
                Show();
        }

        void ShowStreaks(StreakView streaks)
        {
            StreakRows = streaks.Rows;
            this.RaisePropertyChanged(nameof(StreakRows));
            winsSeries.Values = streaks.Wins;
            lossesSeries.Values = streaks.Losses;
            streakAxis.Labels = streaks.Labels;
        }

        /// <summary>The streak table and chart figures, worked out off the UI thread.</summary>
        internal sealed record StreakView(IReadOnlyList<StreakLengthRow> Rows, List<BarPoint> Wins, List<BarPoint> Losses, List<string> Labels)
        {
            public static StreakView From(Dictionary<long, long> streaks)
            {
                streaks ??= new Dictionary<long, long>();
                var (wins, losses) = BuildStreakPoints(streaks);
                return new StreakView(BuildStreakRows(streaks), wins, losses, BuildStreakLabels(streaks).ToList());
            }
        }

        /// <summary>The chart's bars: one categorical position per streak, ascending, matching <see cref="BuildStreakLabels"/>.</summary>
        internal static (List<BarPoint> Wins, List<BarPoint> Losses) BuildStreakPoints(Dictionary<long, long> streaks)
        {
            var wins = new List<BarPoint>();
            var losses = new List<BarPoint>();
            if (streaks == null)
                return (wins, losses);
            long[] orderedKeys = streaks.Keys.OrderBy(k => k).ToArray();
            for (int position = 0; position < orderedKeys.Length; position++)
            {
                long streak = orderedKeys[position];
                (streak > 0 ? wins : losses).Add(new BarPoint(position, streaks[streak]));
            }
            return (wins, losses);
        }

        internal static string[] BuildStreakLabels(Dictionary<long, long> streaks)
        {
            if (streaks == null || streaks.Count == 0)
                return Array.Empty<string>();

            var labels = new List<string>();

            // Match the labels to the same ascending categorical positions used by the chart.
            var sortedKeys = streaks.Keys.OrderBy(k => k).ToArray();
            
            foreach (var key in sortedKeys)
            {
                var streakLength = Math.Abs(key);
                var count = streaks[key];
                
                if (key > 0)
                {
                    labels.Add($"{streakLength} Wins: {count}");
                }
                else
                {
                    labels.Add($"{streakLength} Losses: {count}");
                }
            }
            
            return labels.ToArray();
        }

        internal static IReadOnlyList<StreakLengthRow> BuildStreakRows(Dictionary<long, long> streaks)
            => streaks
                .GroupBy(kv => Math.Abs(kv.Key))
                .Select(g => new StreakLengthRow
                {
                    Streak = g.Key,
                    Wins = g.Where(kv => kv.Key > 0).Sum(kv => kv.Value),
                    Losses = g.Where(kv => kv.Key < 0).Sum(kv => kv.Value)
                })
                .OrderByDescending(r => r.Streak)
                .ToList();

        public ICommand ResetStatsCommand { get; }
        void ResetStats()
        {
            OnResetStats?.Invoke(this, new EventArgs());

        }
    }

    public struct BarPoint
    {
        public BarPoint()
        {

        }

        public BarPoint(long streak, long count)
        {
            Streak = streak;
            Count = count;
        }
        public long Streak { get; set; }
        public long Count { get; set; }
    }
}
