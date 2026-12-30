using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Helpers;
using Gambler.Bot.Classes.Charts;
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
        /// <summary>Whether the user can start the stats over.</summary>
        public bool CanReset { get; set; } = true;

        private SessionStats _sessionStats;

        public SessionStats Stats
        {
            get { return _sessionStats; }
            set { _sessionStats = value; this.RaisePropertyChanged(); }
        }

        public IReadOnlyList<StreakLengthRow> StreakRows { get; set; } = new List<StreakLengthRow>();

        readonly StreakLengthChart streakLengths = new();
        /// <summary>How often each length of streak happened.</summary>
        public BetChart StreakChart => streakLengths.Chart with { YLog = StreakLengthsLog };

        bool streakLengthsLog = Gambler.Bot.Classes.UISettings.Settings.StreakLengthsLog;
        /// <summary>Counts the streak lengths on a log scale.</summary>
        public bool StreakLengthsLog
        {
            get => streakLengthsLog;
            set
            {
                if (streakLengthsLog == value)
                    return;
                streakLengthsLog = value;
                Gambler.Bot.Classes.UISettings.Settings.StreakLengthsLog = value;
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(StreakChart));
            }
        }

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
            streakLengths.Show(streaks.Bars);
        }

        /// <summary>The streak table and chart figures, worked out off the UI thread.</summary>
        internal sealed record StreakView(IReadOnlyList<StreakLengthRow> Rows, StreakLengthChart.Bars Bars)
        {
            public static StreakView From(Dictionary<long, long> streaks)
            {
                streaks ??= new Dictionary<long, long>();
                return new StreakView(BuildStreakRows(streaks), StreakLengthChart.Bars.From(streaks));
            }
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
}
