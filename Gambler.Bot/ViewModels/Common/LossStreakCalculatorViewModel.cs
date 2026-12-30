using Avalonia;
using Gambler.Bot.Strategies.Helpers;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Gambler.Bot.ViewModels.Common
{
    /// <summary>The input and results of <see cref="LossStreakCalculator"/>. Every change recalculates.</summary>
    public class LossStreakCalculatorViewModel : ViewModelBase
    {
        public LossStreakCalculatorViewModel(ILogger logger) : base(logger)
        {
            UpdateChanceOrPayout();
            Recalculate();
        }

        // all nullable: a number box gives null while it is empty

        private decimal? balance = 1;
        public decimal? Balance { get => balance; set => Change(ref balance, value, nameof(Balance)); }

        private decimal? baseBet = 0.000001m;
        public decimal? BaseBet { get => baseBet; set => Change(ref baseBet, value, nameof(BaseBet)); }

        private decimal? increaseOnLoss = 100;
        public decimal? IncreaseOnLoss { get => increaseOnLoss; set => Change(ref increaseOnLoss, value, nameof(IncreaseOnLoss)); }

        private decimal? numberOfBets = 1000;
        public decimal? NumberOfBets { get => numberOfBets; set => Change(ref numberOfBets, value, nameof(NumberOfBets)); }

        private decimal? edge = 1;
        public decimal? Edge { get => edge; set => Change(ref edge, value, nameof(Edge)); }

        // of chance and payout, the one entered last stays as entered; the other follows it and the edge
        bool payoutEntered;

        private decimal? chance = 49.5m;
        public decimal? Chance
        {
            get => chance;
            set
            {
                if (chance == value)
                    return;
                payoutEntered = false;
                Change(ref chance, value, nameof(Chance));
            }
        }

        private decimal? payout;
        public decimal? Payout
        {
            get => payout;
            set
            {
                if (payout == value)
                    return;
                payoutEntered = true;
                Change(ref payout, value, nameof(Payout));
            }
        }

        bool changing;

        void Change(ref decimal? field, decimal? value, string name)
        {
            // while one change is worked out, the number boxes may echo the values they are given
            if (changing || field == value)
                return;
            changing = true;
            try
            {
                field = value;
                this.RaisePropertyChanged(name);
                UpdateChanceOrPayout();
                Recalculate();
            }
            finally
            {
                changing = false;
            }
        }

        void UpdateChanceOrPayout()
        {
            if (payoutEntered)
            {
                chance = Payout is decimal p && Edge is decimal e ? LossStreakCalculator.ChanceForPayout(p, e) : null;
                this.RaisePropertyChanged(nameof(Chance));
            }
            else
            {
                payout = Chance is decimal c && Edge is decimal e ? LossStreakCalculator.PayoutForChance(c, e) : null;
                this.RaisePropertyChanged(nameof(Payout));
            }
        }

        LossStreakResult result;

        /// <summary>The input can be used, so there are results.</summary>
        public bool IsValid => result != null;

        public IReadOnlyList<LossStreakRowView> Rows { get; private set; }

        public string LongestStreakText => result == null ? "" : result.LongestStreak.ToString("n0") + (result.IsCapped ? "+" : "");

        public string StreakChanceText => result?.StreakChance is double p ? FormatChance(p) : "-";

        public string MinimumIncreaseText => result == null ? ""
            : result.MinimumIncrease is decimal increase ? increase.ToString("0.####") + "%" : Text("MinimumIncreaseNone");

        /// <summary>The balance lasts for more losses than are listed.</summary>
        public bool RowsLimited => result != null && result.LongestStreak > result.Rows.Count;

        private string error;
        public string Error { get => error; private set { error = value; this.RaisePropertyChanged(); this.RaisePropertyChanged(nameof(ShowError)); } }
        public bool ShowError => !string.IsNullOrEmpty(Error);

        private string message;
        /// <summary>What came of sending the values to a strategy.</summary>
        public string Message { get => message; private set { message = value; this.RaisePropertyChanged(); this.RaisePropertyChanged(nameof(HasMessage)); } }
        public bool HasMessage => !string.IsNullOrEmpty(Message);

        internal void ShowMessage(string key) => Message = Text(key);

        void Recalculate()
        {
            Message = null;
            LossStreakError problem = ReadInput(out LossStreakInput input);
            result = problem == LossStreakError.None ? LossStreakCalculator.Calculate(input) : null;
            string cannotCover = Text("CannotCover");
            Rows = result?.Rows.Select(row => new LossStreakRowView(row, row.Loss == result.LongestStreak && !result.IsCapped ? cannotCover : "-")).ToList();
            Error = problem == LossStreakError.None ? null : Text("Error." + problem);

            this.RaisePropertyChanged(nameof(IsValid));
            this.RaisePropertyChanged(nameof(Rows));
            this.RaisePropertyChanged(nameof(LongestStreakText));
            this.RaisePropertyChanged(nameof(StreakChanceText));
            this.RaisePropertyChanged(nameof(MinimumIncreaseText));
            this.RaisePropertyChanged(nameof(RowsLimited));
        }

        LossStreakError ReadInput(out LossStreakInput input)
        {
            // an empty box is 0 here, which none of these accept; edge and increase do, so they are checked first
            input = null;
            if (Edge == null)
                return LossStreakError.Edge;
            if (IncreaseOnLoss == null)
                return LossStreakError.Increase;
            decimal bets = Math.Truncate(NumberOfBets ?? 0);
            if (bets < 1 || bets > LossStreakCalculator.MaxNumberOfBets)
                return LossStreakError.NumberOfBets;
            input = new LossStreakInput(Balance ?? 0, BaseBet ?? 0, Chance ?? 0, Edge.Value, IncreaseOnLoss.Value, (int)bets);
            return LossStreakCalculator.Validate(input);
        }

        static string Text(string key)
            => Application.Current?.TryGetResource("Localization.Common.StreakTable." + key, null, out object text) == true && text is string s ? s : key;

        /// <summary>A chance from 0 to 1 as a percentage that never rounds to a false 0 or 100.</summary>
        internal static string FormatChance(double chance)
        {
            double percent = chance * 100;
            if (percent > 0 && percent < 0.0001)
                return percent.ToString("0.###E+0", CultureInfo.CurrentCulture) + "%";
            if (percent < 100 && percent > 99.9999)
                return ">" + 99.9999.ToString(CultureInfo.CurrentCulture) + "%";
            return percent.ToString("0.####", CultureInfo.CurrentCulture) + "%";
        }
    }

    /// <summary>One row of the calculator's table, as shown.</summary>
    public class LossStreakRowView
    {
        public LossStreakRowView(LossStreakRow row, string noProfit)
        {
            Loss = row.Loss;
            Bet = row.Bet;
            TotalBet = row.TotalBet;
            ProfitIfNextWins = row.ProfitIfNextWins?.ToString("0.00000000") ?? noProfit;
            Probability = LossStreakCalculatorViewModel.FormatChance(row.Probability);
        }

        public int Loss { get; }
        public decimal Bet { get; }
        public decimal TotalBet { get; }
        public string ProfitIfNextWins { get; }
        public string Probability { get; }
    }
}
