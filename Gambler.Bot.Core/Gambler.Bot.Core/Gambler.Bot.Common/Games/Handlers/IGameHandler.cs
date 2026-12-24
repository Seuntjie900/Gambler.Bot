using Gambler.Bot.Common.Enums;

namespace Gambler.Bot.Common.Games.Handlers
{
    /// <summary>
    /// Everything that differs between games, in one place: building bets, reading and setting
    /// their direction, chance and payout, simulated results, validation and sending a bet to a
    /// site that offers the game. Look one up with <see cref="GameHandlers"/>.
    /// </summary>
    /// <remarks>
    /// Not every game supports every operation; check the Can… properties first. Unsupported
    /// operations throw <see cref="NotSupportedException"/>.
    /// </remarks>
    public interface IGameHandler
    {
        Games Game { get; }

        /// <summary>The game has a direction a strategy or the high/low switch can change.</summary>
        bool HasDirection { get; }

        /// <summary><see cref="Create"/> works for this game: a chance and direction are enough to bet on it.</summary>
        bool CanCreate { get; }

        /// <summary><see cref="OppositeWins"/> can tell what the other side would have done.</summary>
        bool CanTrackOpposite { get; }

        /// <summary>The simulator and streak table can resolve bets of this game.</summary>
        bool CanSimulate { get; }

        /// <summary>
        /// A bet from a strategy's usual settings: the amount, the chance to win in percent and
        /// the direction. Games paid by multiplier turn the chance into a payout after the edge.
        /// </summary>
        PlaceBet Create(decimal amount, decimal chance, bool high, IGameConfig? config);

        /// <summary>The same bet as <paramref name="previous"/> (chance or payout kept) with a new amount and direction.</summary>
        PlaceBet Repeat(Bet previous, decimal amount, bool high);

        /// <summary>A blank bet for scripts to fill in, or null if scripts cannot bet on this game.</summary>
        PlaceBet? CreateEmpty();

        /// <summary>The bet's direction (true for high), or null if the game has none.</summary>
        bool? GetHigh(Bet bet);

        /// <summary>
        /// Whether the same bet on the other side would have won, or null if that cannot be told:
        /// the game has no other side, or the bet or config lacks what is needed.
        /// </summary>
        /// <remarks>
        /// Always null for range dice: outside the range simply wins when inside loses.
        /// </remarks>
        bool? OppositeWins(Bet bet, IGameConfig? config);

        /// <summary>
        /// Sets the bet's direction. For range dice, which has no high/low, it flips between
        /// inside and outside the range. Does nothing for games without a direction.
        /// </summary>
        void SetDirection(PlaceBet bet, bool high);

        /// <summary>The chance to win in percent, if the game has one.</summary>
        decimal? ChanceToWin(Bet bet, IGameConfig config);

        /// <summary>What a win pays back per unit staked, if the game has a single payout.</summary>
        decimal? Payout(Bet bet, IGameConfig config);

        /// <summary>The profit of a bet (negative, the stake, on a loss).</summary>
        decimal Profit(PlaceBet bet, bool win, IGameConfig config);

        /// <summary>A bet resolved from a provably fair result.</summary>
        Bet FromResult(PlaceBet bet, IGameResult result, IGameConfig config, string serverSeed, string serverSeedHash, string clientSeed, long nonce);

        /// <summary>A bet with the given outcome and a roll or result consistent with it.</summary>
        Bet Forced(PlaceBet bet, bool win, IGameConfig config);

        /// <summary>Checks the bet before it goes to a site. Returns null if it is fine.</summary>
        (ErrorType Type, string Message)? Validate(PlaceBet bet);

        /// <summary>A short description for the log, e.g. "Dice bet: 0.001 at 49.5% chance, High".</summary>
        string Describe(PlaceBet bet);

        /// <summary>True if the site offers this game.</summary>
        bool IsSupportedBy(object site);

        /// <summary>Sends the bet to a site that offers this game.</summary>
        Task<Bet?> PlaceAsync(object site, PlaceBet bet);
    }
}
