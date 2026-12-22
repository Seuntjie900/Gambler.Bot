using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Events;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Sites;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Gambler.Bot.Engine.Executors
{
    /// <summary>Places real bets and carries out real site actions through a <see cref="BaseSite"/>.</summary>
    /// <remarks>
    /// Every bet gets a new GUID. A result that does not carry it, or that repeats one of the last
    /// few bets, is reported as a <see cref="ErrorType.BetMismatch"/> failure instead of being used.
    /// </remarks>
    public sealed class LiveSiteExecutor : IBetExecutor
    {
        const int RecentBetsKept = 10;

        readonly Func<bool>? _isBusy;
        readonly Queue<string> _recentGuids = new();
        readonly object _errorLock = new();
        BetFailure? _errorDuringBet;
        bool _placing;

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
        public BetFailure? LastFailure { get; private set; }

        public decimal TimeToBet(PlaceBet bet) => Site.TimeToBet(bet);

        public async ValueTask<Bet?> PlaceBetAsync(PlaceBet bet, CancellationToken cancellationToken = default)
        {
            if (bet == null)
                throw new ArgumentNullException(nameof(bet));
            string guid = Guid.NewGuid().ToString();
            bet.GUID = guid;

            lock (_errorLock)
            {
                _errorDuringBet = null;
                _placing = true;
            }
            Site.Error += Site_Error;
            Bet? result;
            try
            {
                result = await Site.PlaceBet(bet);
            }
            finally
            {
                Site.Error -= Site_Error;
                lock (_errorLock)
                    _placing = false;
            }

            if (result == null)
            {
                lock (_errorLock)
                    LastFailure = _errorDuringBet ?? BetFailure.Unknown("The site did not accept the bet.");
                return null;
            }
            if (result.Guid != guid || _recentGuids.Contains(result.Guid))
            {
                LastFailure = new BetFailure(ErrorType.BetMismatch, "Last bet did not match the latest bet placed.");
                return null;
            }
            _recentGuids.Enqueue(guid);
            if (_recentGuids.Count > RecentBetsKept)
                _recentGuids.Dequeue();
            LastFailure = null;
            return result;
        }

        void Site_Error(object? sender, ErrorEventArgs e)
        {
            // only betting errors explain a failed bet; a withdraw failing meanwhile does not
            if (!ErrorPolicy.IsBettingError(e.Type))
                return;
            lock (_errorLock)
            {
                if (_placing)
                    _errorDuringBet = new BetFailure(e.Type, e.Message ?? e.Type.ToString());
            }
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
