using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Helpers;
using Avalonia.Media;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Input;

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

        /// <summary>The bars of the streak chart.</summary>
        public IReadOnlyList<StreakBar> StreakBars { get; private set; } = new List<StreakBar>();

        public string name { get; set; }

        public SessionStatsViewModel(Microsoft.Extensions.Logging.ILogger logger) : base(logger)
        {
            name = Guid.NewGuid().ToString();
            ResetStatsCommand = ReactiveCommand.Create(ResetStats);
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
            StreakBars = streaks.Bars;
            this.RaisePropertyChanged(nameof(StreakBars));
        }

        /// <summary>The streak table and chart figures, worked out off the UI thread.</summary>
        internal sealed record StreakView(IReadOnlyList<StreakLengthRow> Rows, IReadOnlyList<StreakBar> Bars)
        {
            public static StreakView From(Dictionary<long, long> streaks)
            {
                streaks ??= new Dictionary<long, long>();
                return new StreakView(BuildStreakRows(streaks), BuildStreakBars(streaks));
            }
        }

        /// <summary>One bar per streak, from the longest losing streak to the longest winning streak.</summary>
        internal static IReadOnlyList<StreakBar> BuildStreakBars(Dictionary<long, long> streaks)
            => streaks
                .OrderBy(kv => kv.Key)
                .Select(kv => new StreakBar(Math.Abs(kv.Key), kv.Value, kv.Key > 0))
                .ToList();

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

    /// <summary>A bar of the streak chart. The chart reads the properties by name.</summary>
    public record StreakBar(long Length, double Count, bool Win)
    {
        /// <summary>Short, because a long session has dozens of bars.</summary>
        public string Label => Length + (Win ? "W" : "L");
        public string Description => $"{Length} {(Win ? "Wins" : "Losses")}: {Count}";
        public IBrush Brush => Win ? Brushes.Green : Brushes.Red;
    }
}
