using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Helpers;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Gambler.Bot.Engine.Executors
{
    /// <summary>
    /// Base for executors that resolve bets locally (simulator, streak table). Keeps a balance and
    /// <see cref="SiteStats"/> in step with every bet, and treats withdraw, bank, invest and tip
    /// as money leaving the balance.
    /// </summary>
    public abstract class OfflineExecutor : IBetExecutor
    {
        protected OfflineExecutor(SiteDetails siteDetails, decimal startingBalance)
        {
            SiteDetails = siteDetails ?? throw new ArgumentNullException(nameof(siteDetails));
            SiteStats = new SiteStats { Balance = startingBalance };
        }

        public SiteStats SiteStats { get; }
        public SiteDetails SiteDetails { get; }
        public virtual string Currency => "";
        public bool IsBusy => false;
        public BetFailure? LastFailure { get; protected set; }

        /// <summary>Offline bets never wait for the site.</summary>
        public decimal TimeToBet(PlaceBet bet) => 0;

        public decimal Balance => SiteStats.Balance;

        /// <summary>
        /// When false, a bet larger than the balance is refused (the simulator stops there).
        /// When true the balance may go negative (the streak table shows it).
        /// </summary>
        public bool AllowNegativeBalance { get; set; }

        public ValueTask<Bet?> PlaceBetAsync(PlaceBet bet, CancellationToken cancellationToken = default)
        {
            if (bet == null)
                throw new ArgumentNullException(nameof(bet));
            if (!AllowNegativeBalance && bet.Amount > SiteStats.Balance)
            {
                LastFailure = new BetFailure(ErrorType.BalanceTooLow, "Balance too low for the next bet.");
                return new ValueTask<Bet?>((Bet?)null);
            }
            if (!SiteDetails.GameSettings.TryGetValue(bet.Game.ToString(), out IGameConfig? config))
                throw new InvalidOperationException($"The site has no settings for {bet.Game}.");

            Bet result = Resolve(bet, config);
            SiteStats.Balance += result.Profit;
            SiteStats.Profit += result.Profit;
            SiteStats.Wagered += result.TotalAmount;
            SiteStats.Bets++;
            if (result.IsWin)
                SiteStats.Wins++;
            else
                SiteStats.Losses++;
            LastFailure = null;
            return new ValueTask<Bet?>(result);
        }

        /// <summary>Works out the outcome of the bet.</summary>
        protected abstract Bet Resolve(PlaceBet bet, IGameConfig config);

        public ValueTask<bool> WithdrawAsync(string address, decimal amount) => Spend(amount);
        public ValueTask<bool> BankAsync(decimal amount) => Spend(amount);
        public ValueTask<bool> InvestAsync(decimal amount) => Spend(amount);
        public ValueTask<bool> TipAsync(string receiver, decimal amount) => Spend(amount);
        public abstract ValueTask<bool> ResetSeedAsync();

        ValueTask<bool> Spend(decimal amount)
        {
            // a site refuses to send more than the balance
            if (!AllowNegativeBalance && amount > SiteStats.Balance)
                return new ValueTask<bool>(false);
            SiteStats.Balance -= amount;
            return new ValueTask<bool>(true);
        }
    }
}
