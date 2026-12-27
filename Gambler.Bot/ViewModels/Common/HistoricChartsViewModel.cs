using Gambler.Bot.Classes;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Storage;
using Gambler.Bot.Storage;
using Gambler.Bot.Strategies.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using GameType = Gambler.Bot.Common.Games.Games;
using ChartBet = Gambler.Bot.ViewModels.Common.LiveChartsViewModel.ChartBet;

namespace Gambler.Bot.ViewModels.Common
{
    /// <summary>A stored betting session the user can pick to chart.</summary>
    public class SessionOption
    {
        public int? Id { get; init; }
        public DateTime End { get; init; }
        public long Bets { get; init; }
        public string Label { get; init; }
        public override string ToString() => Label;
    }

    /// <summary>
    /// Loads bets from bet storage, filtered by site, game, currency, session or date range and "last X bets",
    /// and draws them with the same charts as the live chart.
    /// </summary>
    public class HistoricChartsViewModel : ViewModelBase
    {
        public const string All = "All";
        const int MaxSessions = 500;

        readonly AutoBet bot;
        CancellationTokenSource loadCancel;

        public HistoricChartsViewModel(ILogger logger, AutoBet bot) : base(logger)
        {
            this.bot = bot;
            Chart = ViewModelFactory.Current.Create<LiveChartsViewModel>(false); // not live
            LoadCommand = ReactiveCommand.CreateFromTask(Load);
            CancelCommand = ReactiveCommand.Create(() => loadCancel?.Cancel());
            RefreshFiltersCommand = ReactiveCommand.CreateFromTask(LoadFilterOptions);

            Games = new[] { All }.Concat(StoredGames.Select(g => g.ToString())).ToList();
            selectedGame = bot?.CurrentGame.ToString() is string g && Games.Contains(g) ? g : All;
            sessions.Add(AnySession);
            selectedSession = AnySession;
        }

        public LiveChartsViewModel Chart { get; }

        /// <summary>Games that have their own bet table.</summary>
        static readonly GameType[] StoredGames =
        {
            GameType.Dice, GameType.Limbo, GameType.Crash, GameType.HiLo,
            GameType.Plinko, GameType.Roulette, GameType.Twist
        };

        static readonly SessionOption AnySession = new SessionOption { Label = "Any" };

        #region Filters

        public ObservableCollection<string> Sites { get; } = new() { All };
        string selectedSite = All;
        public string SelectedSite { get => selectedSite; set => this.RaiseAndSetIfChanged(ref selectedSite, value ?? All); }

        public List<string> Games { get; }
        string selectedGame;
        public string SelectedGame { get => selectedGame; set => this.RaiseAndSetIfChanged(ref selectedGame, value ?? All); }

        public ObservableCollection<string> Currencies { get; } = new() { All };
        string selectedCurrency = All;
        public string SelectedCurrency { get => selectedCurrency; set => this.RaiseAndSetIfChanged(ref selectedCurrency, value ?? All); }

        readonly ObservableCollection<SessionOption> sessions = new();
        public ObservableCollection<SessionOption> Sessions => sessions;
        SessionOption selectedSession;
        public SessionOption SelectedSession
        {
            get => selectedSession;
            set
            {
                this.RaiseAndSetIfChanged(ref selectedSession, value ?? AnySession);
                this.RaisePropertyChanged(nameof(UseDates));
            }
        }

        /// <summary>Dates only apply when no session is picked.</summary>
        public bool UseDates => selectedSession?.Id == null;

        DateTime? fromDate;
        public DateTime? FromDate { get => fromDate; set => this.RaiseAndSetIfChanged(ref fromDate, value); }
        DateTime? toDate;
        public DateTime? ToDate { get => toDate; set => this.RaiseAndSetIfChanged(ref toDate, value); }

        decimal? lastBets;
        /// <summary>Only chart the most recent this many matching bets. Empty or 0 means all.</summary>
        public decimal? LastBets { get => lastBets; set => this.RaiseAndSetIfChanged(ref lastBets, value); }

        decimal maxPoints = 5000;
        /// <summary>Most points drawn per line; longer histories are thinned out.</summary>
        public decimal MaxPoints { get => maxPoints; set => this.RaiseAndSetIfChanged(ref maxPoints, value); }

        #endregion

        bool loading;
        public bool Loading
        {
            get => loading;
            set { this.RaiseAndSetIfChanged(ref loading, value); this.RaisePropertyChanged(nameof(NotLoading)); }
        }
        public bool NotLoading => !loading;

        string status = Loc.Text("HistoricCharts.Pick");
        public string Status { get => status; set => this.RaiseAndSetIfChanged(ref status, value); }

        public ICommand LoadCommand { get; }
        public ICommand CancelCommand { get; }
        public ICommand RefreshFiltersCommand { get; }

        bool StorageOff => bot?.Storage == null;

        BotContext NewContext() => bot.Storage.CreateContext();

        /// <summary>Fills the site, currency and session lists from storage.</summary>
        public async Task LoadFilterOptions()
        {
            if (StorageOff)
            {
                Status = Loc.Text("HistoricCharts.StorageOff");
                return;
            }
            try
            {
                await bot.BetStore.FlushAsync();
                var (sites, currencies, stored) = await Task.Run(() =>
                {
                    using var db = NewContext();
                    var siteSet = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                    var currencySet = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var game in StoredGames)
                    {
                        var q = BetsOf(db, game);
                        siteSet.UnionWith(q.Select(b => b.Site).Distinct().ToList().Where(s => !string.IsNullOrEmpty(s)));
                        currencySet.UnionWith(q.Select(b => b.Currency).Distinct().ToList().Where(s => !string.IsNullOrEmpty(s)));
                    }
                    var sessionList = db.Sessions.AsNoTracking()
                        .Where(s => !s.Simulation && s.Bets > 0)
                        .OrderByDescending(s => s.SessionStatsId)
                        .Take(MaxSessions)
                        .Select(s => new { s.SessionStatsId, s.StartTime, s.EndTime, s.Bets, s.Profit })
                        .ToList();
                    return (siteSet.ToList(), currencySet.ToList(), sessionList);
                });

                Replace(Sites, sites, ref selectedSite, bot?.SiteName, nameof(SelectedSite));
                Replace(Currencies, currencies, ref selectedCurrency, bot?.CurrentCurrency, nameof(SelectedCurrency));

                int? currentId = bot?.Stats?.SessionStatsId;
                Deselect(ref selectedSession, nameof(SelectedSession));
                sessions.Clear();
                sessions.Add(AnySession);
                foreach (var s in stored)
                {
                    bool running = s.SessionStatsId == currentId;
                    sessions.Add(new SessionOption
                    {
                        Id = s.SessionStatsId,
                        End = running ? DateTime.Now : s.EndTime,
                        Bets = s.Bets,
                        Label = Loc.Text("HistoricCharts.SessionLabel", s.SessionStatsId, s.StartTime,
                            running ? Loc.Text("HistoricCharts.Now") : s.EndTime.ToString("g"), s.Bets, s.Profit)
                    });
                }
                SelectedSession = AnySession;
                Status = Loc.Text("HistoricCharts.Stored", sites.Count, stored.Count);
            }
            catch (Exception e)
            {
                _logger?.LogError(e, "Failed to read chart filters from bet storage");
                Status = Loc.Text("HistoricCharts.ReadFailed", e.Message);
            }
        }

        /// <summary>
        /// Emptying a list empties its box, and choosing what was chosen already is no change that would fill
        /// it again. So first choose nothing.
        /// </summary>
        void Deselect<T>(ref T selected, string property) where T : class
        {
            selected = null;
            this.RaisePropertyChanged(property);
        }

        void Replace(ObservableCollection<string> target, List<string> values, ref string selected, string preferred, string property)
        {
            var keep = selected;
            Deselect(ref selected, property);
            target.Clear();
            target.Add(All);
            foreach (var v in values)
                target.Add(v);
            var match = target.FirstOrDefault(v => string.Equals(v, preferred, StringComparison.OrdinalIgnoreCase))
                ?? target.FirstOrDefault(v => v == keep)
                ?? All;
            selected = match;
            this.RaisePropertyChanged(property);
        }

        static IQueryable<Bet> BetsOf(BotContext db, GameType game) => game switch
        {
            GameType.Dice => db.DiceBets.AsNoTracking(),
            GameType.Limbo => db.LimboBets.AsNoTracking(),
            GameType.Crash => db.CrashBets.AsNoTracking(),
            GameType.HiLo => db.HiLoBets.AsNoTracking(),
            GameType.Plinko => db.PlinkoBets.AsNoTracking(),
            GameType.Roulette => db.RouletteBets.AsNoTracking(),
            GameType.Twist => db.TwistBets.AsNoTracking(),
            _ => Enumerable.Empty<Bet>().AsQueryable()
        };

        async Task Load()
        {
            if (StorageOff)
            {
                Status = Loc.Text("HistoricCharts.StorageOff");
                return;
            }
            loadCancel?.Cancel();
            loadCancel = new CancellationTokenSource();
            var token = loadCancel.Token;
            Loading = true;
            Status = Loc.Text("HistoricCharts.Loading");
            try
            {
                // bets are saved in the background: make sure the latest ones are in the database first
                await bot.BetStore.FlushAsync(token);
                var filter = new Filter(SelectedSite, SelectedGame, SelectedCurrency, SelectedSession,
                    FromDate, ToDate, (long)(LastBets ?? 0));
                var bets = await Task.Run(() => Query(filter, token), token);
                token.ThrowIfCancellationRequested();

                decimal? maxRoll = null;
                if (bot?.GetCurrentSite() is iDice dice && (filter.Site == All || string.Equals(filter.Site, bot.SiteName, StringComparison.OrdinalIgnoreCase)))
                    maxRoll = dice.DiceSettings?.MaxRoll;

                Chart.LoadHistory(bets.Select(b => b.Bet).ToList(), maxRoll, (int)Math.Max(100, MaxPoints));
                Status = bets.Count == 0
                    ? Loc.Text("HistoricCharts.NoneFound")
                    : Loc.Text("HistoricCharts.Loaded", bets.Count, bets[0].Time, bets[^1].Time, bets.Sum(b => b.Bet.Profit));
            }
            catch (OperationCanceledException)
            {
                Status = Loc.Text("HistoricCharts.Cancelled");
            }
            catch (Exception e)
            {
                _logger?.LogError(e, "Failed to load historic chart bets");
                Status = Loc.Text("HistoricCharts.LoadFailed", e.Message);
            }
            finally
            {
                Loading = false;
            }
        }

        record Filter(string Site, string Game, string Currency, SessionOption Session, DateTime? From, DateTime? To, long Last);

        record struct StoredBet(DateTime Time, ChartBet Bet);

        /// <summary>Applies the site and currency filters in the database query.</summary>
        static IQueryable<T> Where<T>(IQueryable<T> q, Filter f) where T : Bet
        {
            if (f.Site != All)
                q = q.Where(b => b.Site == f.Site);
            if (f.Currency != All)
                q = q.Where(b => b.Currency == f.Currency);
            return q;
        }

        List<StoredBet> Query(Filter f, CancellationToken token)
        {
            using var db = NewContext();
            var games = f.Game == All ? StoredGames : StoredGames.Where(g => g.ToString() == f.Game).ToArray();
            var result = new List<StoredBet>();
            foreach (var game in games)
            {
                token.ThrowIfCancellationRequested();
                // Dates are stored as decimals, which SQLite can't compare or sort reliably,
                // so date filtering and ordering happen here after the rows are read.
                if (game == GameType.Dice)
                {
                    foreach (var b in Where(db.DiceBets.AsNoTracking(), f).Select(b => new { b.Date, b.Profit, b.TotalAmount, b.IsWin, b.Edge, b.Roll, b.Chance, b.High }).AsEnumerable())
                    {
                        var time = Epoch.DateFromDecimal(b.Date);
                        result.Add(new StoredBet(time, new ChartBet(b.Profit, b.TotalAmount, b.IsWin, b.Edge, true, b.Roll, b.Chance, b.High, (double)b.Date)));
                    }
                }
                else
                {
                    foreach (var b in Where(BetsOf(db, game), f).Select(b => new { b.Date, b.Profit, b.TotalAmount, b.IsWin, b.Edge }).AsEnumerable())
                    {
                        var time = Epoch.DateFromDecimal(b.Date);
                        result.Add(new StoredBet(time, new ChartBet(b.Profit, b.TotalAmount, b.IsWin, b.Edge, false, 0, 0, false, (double)b.Date)));
                    }
                }
            }
            token.ThrowIfCancellationRequested();

            IEnumerable<StoredBet> filtered = result;
            long last = f.Last;
            if (f.Session?.Id != null)
            {
                // Sessions keep their end time and bet count (their start time is reset on every Start),
                // so a session is its last N bets up to its end. Sites store bet times as either local or UTC,
                // so allow for both.
                var end = f.Session.End;
                var cutoff = (end > end.ToUniversalTime() ? end : end.ToUniversalTime()).AddSeconds(1);
                filtered = filtered.Where(b => b.Time <= cutoff);
                last = last > 0 ? Math.Min(last, f.Session.Bets) : f.Session.Bets;
            }
            else
            {
                if (f.From.HasValue)
                    filtered = filtered.Where(b => b.Time >= f.From.Value.Date);
                if (f.To.HasValue)
                    filtered = filtered.Where(b => b.Time < f.To.Value.Date.AddDays(1));
            }

            var ordered = filtered.OrderBy(b => b.Time).ToList();
            if (last > 0 && ordered.Count > last)
                ordered = ordered.GetRange(ordered.Count - (int)last, (int)last);
            return ordered;
        }
    }
}
