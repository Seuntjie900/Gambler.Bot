using Avalonia.Threading;
using Gambler.Bot.Classes;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Engine;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.Twist;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using GameType = Gambler.Bot.Common.Games.Games;

namespace Gambler.Bot.ViewModels.Common
{
    /// <summary>
    /// Runs the current strategy and bet settings against a win/loss sequence the user defines,
    /// instead of against random rolls, and shows each bet with its running profit.
    /// </summary>
    public class StreakTableViewModel : ViewModelBase
    {
        public const int DefaultNumberOfBets = 100;
        public const int MaxNumberOfBets = 100000;

        public event EventHandler<CanSimulateEventArgs> CanStart;

        public StreakTableViewModel(ILogger logger) : base(logger)
        {
            CalculateCommand = ReactiveCommand.CreateFromTask(Calculate);
            AllLossesCommand = ReactiveCommand.Create(() => SetAll(false));
            AllWinsCommand = ReactiveCommand.Create(() => SetAll(true));
            InvertCommand = ReactiveCommand.Create(Invert);
            Calculator = new LossStreakCalculatorViewModel(logger);
            SendToMartingaleCommand = ReactiveCommand.Create(SendToMartingale);
            ResizeRows();
        }

        private AutoBet bot;
        public AutoBet Bot
        {
            get => bot;
            set
            {
                bot = value;
                Game = bot?.CurrentGame ?? GameType.Dice;
                this.RaisePropertyChanged();
            }
        }

        private GameType game = GameType.Dice;
        public GameType Game
        {
            get => game;
            set { game = value; this.RaisePropertyChanged(); ClearResults(); UseSiteEdge(); }
        }

        public ObservableCollection<StreakTableRow> Rows { get; } = new ObservableCollection<StreakTableRow>();

        private int numberOfBets = DefaultNumberOfBets;
        public int NumberOfBets
        {
            get => numberOfBets;
            set
            {
                int clamped = Math.Clamp(value, 1, MaxNumberOfBets);
                if (clamped == numberOfBets && Rows.Count == clamped)
                    return;
                numberOfBets = clamped;
                this.RaisePropertyChanged();
                ResizeRows();
            }
        }

        private decimal startingBalance = 1;
        public decimal StartingBalance
        {
            get => startingBalance;
            set { startingBalance = value; this.RaisePropertyChanged(); ClearResults(); }
        }

        private bool applyStopConditions = true;
        /// <summary>Whether bet-setting stop conditions (and stops requested by the strategy) end the run.</summary>
        public bool ApplyStopConditions
        {
            get => applyStopConditions;
            set { applyStopConditions = value; this.RaisePropertyChanged(); ClearResults(); }
        }

        private bool applyResetConditions = true;
        /// <summary>Whether bet-setting reset conditions reset the strategy.</summary>
        public bool ApplyResetConditions
        {
            get => applyResetConditions;
            set { applyResetConditions = value; this.RaisePropertyChanged(); ClearResults(); }
        }

        private bool calculating;
        public bool Calculating
        {
            get => calculating;
            set { calculating = value; this.RaisePropertyChanged(); this.RaisePropertyChanged(nameof(NotCalculating)); }
        }
        public bool NotCalculating => !Calculating;

        private string error;
        public string Error
        {
            get => error;
            set { error = value; this.RaisePropertyChanged(); this.RaisePropertyChanged(nameof(ShowError)); }
        }
        public bool ShowError => !string.IsNullOrWhiteSpace(Error);

        private bool hasResults;
        public bool HasResults
        {
            get => hasResults;
            set { hasResults = value; this.RaisePropertyChanged(); }
        }

        private decimal finalProfit;
        public decimal FinalProfit { get => finalProfit; set { finalProfit = value; this.RaisePropertyChanged(); } }

        private decimal lowestProfit;
        /// <summary>The lowest cumulative profit reached: the bankroll the sequence needs.</summary>
        public decimal LowestProfit { get => lowestProfit; set { lowestProfit = value; this.RaisePropertyChanged(); } }

        private decimal largestBet;
        public decimal LargestBet { get => largestBet; set { largestBet = value; this.RaisePropertyChanged(); } }

        private int wins;
        public int Wins { get => wins; set { wins = value; this.RaisePropertyChanged(); } }

        private int losses;
        public int Losses { get => losses; set { losses = value; this.RaisePropertyChanged(); } }

        /// <summary>The loss streak calculator on the second tab. It shares the selected game.</summary>
        public LossStreakCalculatorViewModel Calculator { get; }

        public ICommand SendToMartingaleCommand { get; }

        /// <summary>Gives the calculator the edge of the selected game, if the current site has the game.</summary>
        void UseSiteEdge()
        {
            var games = Bot?.GetCurrentSite()?.SiteDetails?.GameSettings;
            if (games != null && games.TryGetValue(Game.ToString(), out IGameConfig config) && config != null)
                Calculator.Edge = config.Edge;
        }

        /// <summary>
        /// Puts the calculator's values in the selected Martingale strategy. It does not switch to Martingale
        /// itself: that would drop changes not yet saved in the editor of the strategy in use.
        /// </summary>
        void SendToMartingale()
        {
            if (!Calculator.IsValid)
                return;
            var args = new CanSimulateEventArgs { CanSimulate = true };
            CanStart?.Invoke(this, args);
            if (!args.CanSimulate || Bot?.Strategy is not Martingale martingale)
            {
                Calculator.ShowMessage("SendNeedsMartingale");
                return;
            }
            // the other games do not take a chance as entered
            if (Game != Bot.CurrentGame || Game is not (GameType.Dice or GameType.Twist or GameType.Limbo or GameType.Crash))
            {
                Calculator.ShowMessage("SendWrongGame");
                return;
            }
            martingale.MinBet = Calculator.BaseBet.Value;
            martingale.BaseChance = Calculator.Chance.Value;
            martingale.BaseMultiplier = 1m + Calculator.IncreaseOnLoss.Value / 100m;
            // set again so the main window shows the new values
            Bot.Strategy = martingale;
            Calculator.ShowMessage("Sent");
        }

        public ICommand CalculateCommand { get; }
        public ICommand AllLossesCommand { get; }
        public ICommand AllWinsCommand { get; }
        public ICommand InvertCommand { get; }

        void ResizeRows()
        {
            while (Rows.Count > numberOfBets)
            {
                var row = Rows[^1];
                row.PropertyChanged -= Row_PropertyChanged;
                Rows.RemoveAt(Rows.Count - 1);
            }
            while (Rows.Count < numberOfBets)
            {
                var row = new StreakTableRow(Rows.Count + 1);
                row.PropertyChanged += Row_PropertyChanged;
                Rows.Add(row);
            }
            ClearResults();
            UpdateCounts();
        }

        bool bulkUpdate;
        private void Row_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (bulkUpdate || e.PropertyName != nameof(StreakTableRow.IsWin))
                return;
            ClearResults();
            UpdateCounts();
        }

        void SetAll(bool win)
        {
            bulkUpdate = true;
            foreach (var row in Rows)
                row.IsWin = win;
            bulkUpdate = false;
            ClearResults();
            UpdateCounts();
        }

        void Invert()
        {
            bulkUpdate = true;
            foreach (var row in Rows)
                row.IsWin = !row.IsWin;
            bulkUpdate = false;
            ClearResults();
            UpdateCounts();
        }

        void UpdateCounts()
        {
            Wins = Rows.Count(x => x.IsWin);
            Losses = Rows.Count - Wins;
        }

        /// <summary>Results no longer match the data set once it changes, so they are blanked.</summary>
        void ClearResults()
        {
            if (!HasResults)
                return;
            foreach (var row in Rows)
                row.ClearResult();
            HasResults = false;
            FinalProfit = 0;
            LowestProfit = 0;
            LargestBet = 0;
        }

        async Task Calculate()
        {
            Error = "";
            var args = new CanSimulateEventArgs { CanSimulate = true };
            CanStart?.Invoke(this, args);
            if (!args.CanSimulate)
            {
                Error = Loc.Text("Common.StreakTable.Unavailable");
                return;
            }
            if (Game != GameType.Dice && Game != GameType.Twist && Game != GameType.Limbo)
            {
                Error = Loc.Text("Common.StreakTable.WrongGame", Game);
                return;
            }

            bool[] outcomes = Rows.Select(x => x.IsWin).ToArray();
            Calculating = true;
            try
            {
                var site = Bot.GetCurrentSite().SiteDetails;
                var results = await Task.Run(() => StreakRunner.Run(outcomes, site, Bot.Strategy, Bot.BetSettings, Game, StartingBalance, ApplyStopConditions, ApplyResetConditions));
                Apply(results);
            }
            catch (Exception e)
            {
                _logger?.LogError(e, "Streak table calculation failed");
                Error = Loc.Text("Common.StreakTable.Failed", e.Message);
            }
            finally
            {
                Calculating = false;
            }
        }

        void Apply(List<StreakResult> results)
        {
            if (!Dispatcher.UIThread.CheckAccess())
            {
                Dispatcher.UIThread.Invoke(() => Apply(results));
                return;
            }
            for (int i = 0; i < Rows.Count; i++)
            {
                if (i < results.Count)
                    Rows[i].SetResult(results[i]);
                else
                    Rows[i].SetNotPlaced();
            }
            var placed = results.Where(x => x.Placed).ToList();
            FinalProfit = placed.Count > 0 ? placed[^1].CumulativeProfit : 0;
            LowestProfit = placed.Count > 0 ? Math.Min(0, placed.Min(x => x.CumulativeProfit)) : 0;
            LargestBet = placed.Count > 0 ? placed.Max(x => x.Amount) : 0;
            HasResults = true;
        }
    }

    public class StreakTableRow : ReactiveObject
    {
        public StreakTableRow(int betNumber)
        {
            BetNumber = betNumber;
        }

        public int BetNumber { get; }

        private bool isWin;
        public bool IsWin
        {
            get => isWin;
            set => this.RaiseAndSetIfChanged(ref isWin, value);
        }

        private decimal? amount;
        public decimal? Amount { get => amount; private set => this.RaiseAndSetIfChanged(ref amount, value); }

        private decimal? chance;
        public decimal? Chance { get => chance; private set => this.RaiseAndSetIfChanged(ref chance, value); }

        private decimal? payout;
        public decimal? Payout { get => payout; private set => this.RaiseAndSetIfChanged(ref payout, value); }

        private string direction;
        public string Direction { get => direction; private set => this.RaiseAndSetIfChanged(ref direction, value); }

        private decimal? profit;
        public decimal? Profit { get => profit; private set => this.RaiseAndSetIfChanged(ref profit, value); }

        private decimal? cumulativeProfit;
        public decimal? CumulativeProfit { get => cumulativeProfit; private set => this.RaiseAndSetIfChanged(ref cumulativeProfit, value); }

        private decimal? balance;
        public decimal? Balance { get => balance; private set => this.RaiseAndSetIfChanged(ref balance, value); }

        private string note;
        public string Note { get => note; private set => this.RaiseAndSetIfChanged(ref note, value); }

        internal void SetResult(StreakResult r)
        {
            if (!r.Placed)
            {
                SetNotPlaced(r.Note);
                return;
            }
            Amount = r.Amount;
            Chance = r.Chance;
            Payout = r.Payout;
            Direction = r.High.HasValue ? (Loc.Text(r.High.Value ? "Common.StreakTable.High" : "Common.StreakTable.Low")) : null;
            Profit = r.Profit;
            CumulativeProfit = r.CumulativeProfit;
            Balance = r.Balance;
            Note = r.Note;
        }

        internal void SetNotPlaced(string reason = null)
        {
            ClearResult();
            Note = string.IsNullOrWhiteSpace(reason) ? Loc.Text("Common.StreakTable.NotPlaced") : Loc.Text("Common.StreakTable.NotPlacedBecause", reason);
        }

        internal void ClearResult()
        {
            Amount = null;
            Chance = null;
            Payout = null;
            Direction = null;
            Profit = null;
            CumulativeProfit = null;
            Balance = null;
            Note = null;
        }
    }
}
