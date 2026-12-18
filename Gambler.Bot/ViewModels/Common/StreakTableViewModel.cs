using Avalonia.Threading;
using Gambler.Bot.Classes;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.Twist;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Strategies.Helpers;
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
            set { game = value; this.RaisePropertyChanged(); ClearResults(); }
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
                Error = "Cannot calculate the streak table. Select a site and strategy, and make sure the bot is not betting.";
                return;
            }
            if (Game != GameType.Dice && Game != GameType.Twist && Game != GameType.Limbo)
            {
                Error = $"The streak table supports Dice, Twist and Limbo, not {Game}.";
                return;
            }

            bool[] outcomes = Rows.Select(x => x.IsWin).ToArray();
            Calculating = true;
            try
            {
                var site = Bot.GetCurrentSite().SiteDetails;
                var results = await Task.Run(() => Run(outcomes, site, Bot.Strategy, Bot.BetSettings, Game, StartingBalance, ApplyStopConditions, ApplyResetConditions));
                Apply(results);
            }
            catch (Exception e)
            {
                _logger?.LogError(e, "Streak table calculation failed");
                Error = "Calculation failed: " + e.Message;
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

        /// <summary>
        /// Mirrors the loop in <see cref="Simulation"/>, but each bet's outcome comes from
        /// <paramref name="outcomes"/> instead of a provably fair roll.
        /// </summary>
        internal static List<StreakResult> Run(bool[] outcomes, SiteDetails site, BaseStrategy sourceStrategy,
            InternalBetSettings sourceBetSettings, GameType game, decimal startingBalance,
            bool applyStopConditions = true, bool applyResetConditions = true)
        {
            // Run against copies so nothing in the run can change the live bot's strategy or bet settings.
            var betSettings = CopyHelper.CreateCopy(sourceBetSettings);
            var results = new List<StreakResult>(outcomes.Length);
            decimal balance = startingBalance;
            decimal profit = 0;
            bool stop = false;
            string stopReason = null;
            var stats = new SessionStats(true);
            var siteStats = new SiteStats { Balance = balance };

            var strategy = CopyHelper.CreateCopy(sourceStrategy.GetType(), sourceStrategy) as BaseStrategy;
            if (strategy is IProgrammerMode prog)
                prog.CreateRuntime();
            strategy.NeedBalance += () => balance;
            strategy.OnNeedStats += (s, e) => stats;
            strategy.Stop += (s, e) => { if (!applyStopConditions) return; stop = true; stopReason = "Stopped by strategy"; };
            if (strategy is IProgrammerMode progMode)
            {
                progMode.SetSimulation(true);
                progMode.LoadScript();
            }

            var config = site.GameSettings[game.ToString()];
            PlaceBet next = strategy.RunReset(game);

            for (int i = 0; i < outcomes.Length; i++)
            {
                if (stop)
                {
                    for (int j = i; j < outcomes.Length; j++)
                        results.Add(new StreakResult { BetNumber = j + 1, Placed = false, Note = j == i ? stopReason : null });
                    break;
                }
                if (next == null)
                    throw new InvalidOperationException("The strategy did not return a bet.");

                if (betSettings.EnableMaxBet && next.Amount > betSettings.MaxBet)
                    next.Amount = betSettings.MaxBet;
                if (betSettings.EnableMinBet && next.Amount < betSettings.MinBet)
                    next.Amount = betSettings.MinBet;

                bool win = outcomes[i];
                Bet bet = CreateBet(next, win, config);
                balance += bet.Profit;
                profit += bet.Profit;
                siteStats.Balance = balance;

                var result = new StreakResult
                {
                    BetNumber = i + 1,
                    Placed = true,
                    Amount = bet.TotalAmount,
                    Profit = bet.Profit,
                    CumulativeProfit = profit,
                    Balance = balance,
                };
                switch (bet)
                {
                    case DiceBet d:
                        result.Chance = d.Chance;
                        result.High = d.High;
                        result.Payout = d.Chance > 0 ? (100m - ((DiceConfig)config).Edge) / d.Chance : null;
                        break;
                    case TwistBet t:
                        result.Chance = t.Chance;
                        result.High = t.High;
                        result.Payout = t.Chance > 0 ? (100m - ((TwistConfig)config).Edge) / t.Chance : null;
                        break;
                    case LimboBet l:
                        result.Payout = l.Payout;
                        result.Chance = l.Payout > 0 ? (100m - ((LimboConfig)config).Edge) / l.Payout : null;
                        break;
                }
                var notes = new List<string>();
                if (balance < 0)
                    notes.Add("Balance below 0");

                bool reset = false;
                PlaceBet newBet = null;
                if (applyResetConditions && betSettings.CheckResetPreStats(bet, win, stats, siteStats))
                {
                    reset = true;
                    newBet = strategy.RunReset(game);
                }
                string response;
                if (applyStopConditions && betSettings.CheckStopPreStats(bet, win, stats, out response, siteStats))
                {
                    stop = true;
                    stopReason = string.IsNullOrWhiteSpace(response) ? "Stop condition met" : response;
                }
                // Bets here take no time, so betting speed is meaningless and its division can throw.
                stats.UpdateStats(bet, win, trackBettingSpeed: false);
                if (strategy is IProgrammerMode pm)
                {
                    pm.UpdateSessionStats(CopyHelper.CreateCopy<SessionStats>(stats));
                    pm.UpdateSiteStats(CopyHelper.CreateCopy<SiteStats>(siteStats));
                    pm.UpdateSite(site, "");
                }
                if (applyResetConditions && betSettings.CheckResetPostStats(bet, win, stats, siteStats))
                {
                    reset = true;
                    newBet = strategy.RunReset(game);
                }
                if (applyStopConditions && betSettings.CheckStopPOstStats(bet, win, stats, out response, siteStats))
                {
                    stop = true;
                    stopReason = string.IsNullOrWhiteSpace(response) ? "Stop condition met" : response;
                }
                if (betSettings.CheckWithdraw(bet, win, stats, out decimal amount, siteStats, out _))
                {
                    balance -= amount;
                    notes.Add($"Withdraw {amount:0.########}");
                }
                if (betSettings.CheckBank(bet, win, stats, out amount, siteStats))
                {
                    balance -= amount;
                    notes.Add($"Bank {amount:0.########}");
                }
                if (betSettings.CheckTips(bet, win, stats, out amount, siteStats, out _))
                {
                    balance -= amount;
                    notes.Add($"Tip {amount:0.########}");
                }
                if (reset)
                    notes.Add("Reset");

                if (!reset)
                    newBet = strategy.CalculateNextBet(bet, win);
                if (betSettings.CheckHighLow(bet, win, stats, out bool newHigh, siteStats))
                {
                    strategy.SetHigh(newHigh);
                    if (newBet is PlaceDiceBet pd)
                        pd.High = newHigh;
                    else if (newBet is PlaceTwistBet pt)
                        pt.High = newHigh;
                }
                result.Balance = balance;
                result.Note = string.Join(", ", notes);
                results.Add(result);
                next = newBet;
            }
            return results;
        }

        /// <summary>Builds a bet with the requested outcome, and a roll/result consistent with it.</summary>
        internal static Bet CreateBet(PlaceBet placeBet, bool win, IGameConfig config)
        {
            Bet bet;
            switch (placeBet)
            {
                case PlaceDiceBet pd:
                    {
                        var cfg = (DiceConfig)config;
                        bet = new DiceBet
                        {
                            TotalAmount = pd.Amount,
                            Chance = pd.Chance,
                            High = pd.High,
                            Roll = ForcedRoll(cfg.MaxRoll, pd.Chance, pd.High, win),
                            Currency = "simulation",
                            DateValue = DateTime.Now,
                        };
                        bet.Profit = win ? ((100m - cfg.Edge) / pd.Chance * pd.Amount) - pd.Amount : -pd.Amount;
                        break;
                    }
                case PlaceTwistBet pt:
                    {
                        var cfg = (TwistConfig)config;
                        bet = new TwistBet
                        {
                            TotalAmount = pt.Amount,
                            Chance = pt.Chance,
                            High = pt.High,
                            Roll = ForcedRoll(cfg.MaxRoll, pt.Chance, pt.High, win),
                            Currency = "simulation",
                            DateValue = DateTime.Now,
                        };
                        bet.Profit = win ? ((100m - cfg.Edge) / pt.Chance * pt.Amount) - pt.Amount : -pt.Amount;
                        break;
                    }
                case PlaceLimboBet pl:
                    {
                        bet = new LimboBet
                        {
                            TotalAmount = pl.Amount,
                            Payout = pl.Payout,
                            Result = win ? pl.Payout : (pl.Payout > 1 ? 1m : 0m),
                            Currency = "simulation",
                            DateValue = DateTime.Now,
                        };
                        bet.Profit = win ? (pl.Payout * pl.Amount) - pl.Amount : -pl.Amount;
                        break;
                    }
                default:
                    throw new NotSupportedException($"{placeBet?.GetType().Name ?? "No bet"} is not supported by the streak table.");
            }
            bet.IsWin = win;
            return bet;
        }

        /// <summary>The midpoint of the winning or losing range, so scripts reading the roll see a matching value.</summary>
        static decimal ForcedRoll(decimal maxRoll, decimal chance, bool high, bool win)
        {
            decimal lossSize = maxRoll - chance;
            if (high)
                return win ? maxRoll - chance / 2m : lossSize / 2m;
            return win ? chance / 2m : chance + lossSize / 2m;
        }
    }

    public class StreakResult
    {
        public int BetNumber { get; set; }
        public bool Placed { get; set; }
        public decimal Amount { get; set; }
        public decimal? Chance { get; set; }
        public decimal? Payout { get; set; }
        public bool? High { get; set; }
        public decimal Profit { get; set; }
        public decimal CumulativeProfit { get; set; }
        public decimal Balance { get; set; }
        public string Note { get; set; }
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
            Direction = r.High.HasValue ? (r.High.Value ? "High" : "Low") : null;
            Profit = r.Profit;
            CumulativeProfit = r.CumulativeProfit;
            Balance = r.Balance;
            Note = r.Note;
        }

        internal void SetNotPlaced(string reason = null)
        {
            ClearResult();
            Note = string.IsNullOrWhiteSpace(reason) ? "Not placed" : $"Not placed: {reason}";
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
