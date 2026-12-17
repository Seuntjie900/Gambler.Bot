using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Helpers;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView.Painting;
using ReactiveUI;
using SkiaSharp;
using System;
using System.Collections.Generic;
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

        public string[] StreakLabels { get; set; } = Array.Empty<string>();

        public string name { get; set; }

        public SessionStatsViewModel(Microsoft.Extensions.Logging.ILogger logger) : base(logger)
        {
            name = Guid.NewGuid().ToString();
            ResetStatsCommand = ReactiveCommand.Create(ResetStats);
        }

        public void StatsUpdated(SessionStats stats)
        {
            this.Stats = CopyHelper.CreateCopy(stats);
            StreakRows = BuildStreakRows(stats.Streaks);
            var chart = BuildStreakChart(stats.Streaks);
            StreakSeries = chart;
            this.RaisePropertyChanged(nameof(StreakRows));
            this.RaisePropertyChanged(nameof(StreakSeries));
            this.RaisePropertyChanged(nameof(StreakLabels));
        }

        internal static ISeries[] BuildStreakChart(Dictionary<long, long> streaks)
        {
            if (streaks == null || streaks.Count == 0)
                return (Array.Empty<ISeries>());

            

            List<BarPoint> wins = new List<BarPoint>();
            List<BarPoint> losses = new List<BarPoint>();

            foreach (var x in streaks.Keys)
            {
                if (x > 0)
                {
                    wins.Add(new BarPoint(x, streaks[x]));
                }
                else
                {
                    losses.Add(new BarPoint(x, streaks[x]));
                }

            }

            var winsSeries = new ColumnSeries<BarPoint>
            {
                Values = wins,
                Name = "Wins",
                Fill = new SolidColorPaint(SKColors.Green),

            };
            var lossesSeries = new ColumnSeries<BarPoint>
            {
                Values = losses,
                Name = "Losses",
                Fill = new SolidColorPaint(SKColors.Red)
            };
            return (new ISeries[] { winsSeries, lossesSeries });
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
