using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Helpers;
using System.Threading;
using System.Threading.Tasks;

namespace Gambler.Bot.Engine
{
    /// <summary>
    /// Carries out bets and site actions for a betting session. The live site, the simulator and
    /// the streak table each provide one, so the betting logic itself is shared.
    /// </summary>
    public interface IBetExecutor
    {
        /// <summary>The user's stats on the site (balance etc.), as conditions and strategies see them.</summary>
        SiteStats SiteStats { get; }

        /// <summary>Site details (game settings, edge etc.) as programmer mode sees them.</summary>
        SiteDetails SiteDetails { get; }

        /// <summary>The currency in use.</summary>
        string Currency { get; }

        /// <summary>
        /// True while the site is busy with an action or error that must finish before the next bet.
        /// </summary>
        bool IsBusy { get; }

        /// <summary>
        /// Why the last <see cref="PlaceBetAsync"/> returned null, if the executor knows; null after a placed bet.
        /// </summary>
        BetFailure? LastFailure { get; }

        /// <summary>Milliseconds the site still needs before it accepts this bet (0 if none).</summary>
        decimal TimeToBet(PlaceBet bet);

        /// <summary>Places the bet. Returns null if it could not be placed.</summary>
        ValueTask<Bet?> PlaceBetAsync(PlaceBet bet, CancellationToken cancellationToken = default);

        ValueTask<bool> WithdrawAsync(string address, decimal amount);
        ValueTask<bool> BankAsync(decimal amount);
        ValueTask<bool> InvestAsync(decimal amount);
        ValueTask<bool> TipAsync(string receiver, decimal amount);

        /// <summary>Resets the seed, with a newly generated client seed where the site allows it.</summary>
        ValueTask<bool> ResetSeedAsync();
    }
}
