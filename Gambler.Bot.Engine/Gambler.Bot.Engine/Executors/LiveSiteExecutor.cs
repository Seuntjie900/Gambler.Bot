using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Sites;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Gambler.Bot.Engine.Executors
{
    /// <summary>Places real bets and carries out real site actions through a <see cref="BaseSite"/>.</summary>
    public sealed class LiveSiteExecutor : IBetExecutor
    {
        readonly Func<bool>? _isBusy;

        /// <param name="site">The logged-in site.</param>
        /// <param name="isBusy">Extra busy check from the host (e.g. errors still being handled).</param>
        public LiveSiteExecutor(BaseSite site, Func<bool>? isBusy = null)
        {
            Site = site ?? throw new ArgumentNullException(nameof(site));
            _isBusy = isBusy;
        }

        public BaseSite Site { get; }
        public SiteStats SiteStats => Site.Stats;
        public SiteDetails SiteDetails => Site.SiteDetails;
        public string Currency => Site.CurrentCurrency;
        public bool IsBusy => Site.ActiveActions.Count > 0 || (_isBusy?.Invoke() ?? false);
        public string? LastFailureReason { get; private set; }

        public async ValueTask<Bet?> PlaceBetAsync(PlaceBet bet, CancellationToken cancellationToken = default)
        {
            Bet? result = await Site.PlaceBet(bet);
            LastFailureReason = result == null ? "The site did not accept the bet." : null;
            return result;
        }

        public async ValueTask<bool> WithdrawAsync(string address, decimal amount) => await Site.Withdraw(address, amount);
        public async ValueTask<bool> BankAsync(decimal amount) => await Site.Bank(amount);
        public async ValueTask<bool> InvestAsync(decimal amount) => await Site.Invest(amount);
        public async ValueTask<bool> TipAsync(string receiver, decimal amount) => await Site.SendTip(receiver, amount);

        public async ValueTask<bool> ResetSeedAsync()
        {
            if (!Site.CanChangeSeed)
                return false;
            return await Site.ResetSeed(Site.GenerateNewClientSeed()) != null;
        }
    }
}
