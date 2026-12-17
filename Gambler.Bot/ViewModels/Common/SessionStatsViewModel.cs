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

        public ISeries[] StreakSeries { get; set; } = Array.Empty<ISeries>();

        public Axis[] StreakAxes { get; set; } = Array.Empty<Axis>();

        public string name { get; set; }

        public SessionStatsViewModel(Microsoft.Extensions.Logging.ILogger logger) : base(logger)
        {
            name = Guid.NewGuid().ToString();
            ResetStatsCommand = ReactiveCommand.Create(ResetStats);
            StreakAxes = Array.Empty<Axis>();
        }

        private long _lastStreakVersion = long.MinValue;

        public void StatsUpdated(SessionStats stats)
        {
            this.Stats = CopyHelper.CreateCopy(stats);
            long version = stats.NumStreaks;
            if (version != _lastStreakVersion)
            {
                _lastStreakVersion = version;
                StreakRows = BuildStreakRows(stats.Streaks);
                StreakSeries = BuildStreakChart(stats.Streaks);
                StreakAxes = new Axis[]
                {
                    new Axis
                    {
                        Labels = new List<string>(BuildStreakLabels(stats.Streaks))
                    }
                };
                this.RaisePropertyChanged(nameof(StreakRows));
                this.RaisePropertyChanged(nameof(StreakSeries));
                this.RaisePropertyChanged(nameof(StreakAxes));
            }
        }

        internal static ISeries[] BuildStreakChart(Dictionary<long, long> streaks)
        {
            if (streaks == null || streaks.Count == 0)
                return (Array.Empty<ISeries>());

            

            var orderedKeys = streaks.Keys.OrderBy(k => k).ToArray();
            var positions = Enumerable.Range(0, orderedKeys.Length)
                .ToDictionary(index => orderedKeys[index], index => index);

            var wins = new List<BarPoint>();
            var losses = new List<BarPoint>();

            foreach (var streak in orderedKeys)
            {
                var position = positions[streak];

                if (streak > 0)
                {
                    wins.Add(new BarPoint(position, streaks[streak]));
                }
                else
                {
                    losses.Add(new BarPoint(position, streaks[streak]));
                }
            }

            var winsSeries = new ColumnSeries<BarPoint>
            {
                Values = wins,
                Name = "Wins",
                Fill = new SolidColorPaint(SKColors.Green),
                AnimationsSpeed = TimeSpan.Zero
            };
            var lossesSeries = new ColumnSeries<BarPoint>
            {
                Values = losses,
                Name = "Losses",
                Fill = new SolidColorPaint(SKColors.Red),
                AnimationsSpeed = TimeSpan.Zero
            };
            return (new ISeries[] { winsSeries, lossesSeries });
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
