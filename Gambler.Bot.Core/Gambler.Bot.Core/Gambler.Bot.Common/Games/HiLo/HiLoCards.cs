using System;

namespace Gambler.Bot.Common.Games.HiLo
{
    /// <summary>
    /// The arithmetic of a one-guess high/low bet. Every card is drawn from a full deck, so the only
    /// chances there are to pick from are 1 to 12 winning ranks out of 13.
    /// </summary>
    /// <remarks>Ranks run from 1 (ace, the lowest) to 13 (king, the highest).</remarks>
    public static class HiLoCards
    {
        public const int Ranks = 13;
        public const int MaxWinningRanks = Ranks - 1;

        static readonly string[] Names = { "A", "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K" };

        /// <summary>The number of winning ranks whose chance is closest to <paramref name="chance"/> (in percent).</summary>
        public static int WinningRanks(decimal chance)
            => (int)Math.Clamp(Math.Round(Math.Clamp(chance, 0, 100) * Ranks / 100m, MidpointRounding.AwayFromZero), 1, MaxWinningRanks);

        /// <summary>The chance to win, in percent, with this many winning ranks.</summary>
        public static decimal Chance(int winningRanks) => winningRanks * 100m / Ranks;

        /// <summary>
        /// How many ranks win from <paramref name="card"/>.
        /// </summary>
        /// <param name="equalLoses">True if drawing the same rank loses, false if it wins.</param>
        public static int WinningRanks(int card, bool high, bool equalLoses)
            => (high ? Ranks - card : card - 1) + (equalLoses ? 0 : 1);

        /// <summary>The card to start from to have this many winning ranks.</summary>
        public static int StartCard(int winningRanks, bool high, bool equalLoses)
        {
            int others = winningRanks - (equalLoses ? 0 : 1); // winning ranks besides the card's own
            return high ? Ranks - others : others + 1;
        }

        /// <summary>True if <paramref name="result"/> wins against <paramref name="card"/>.</summary>
        public static bool Wins(int card, int result, bool high, bool equalLoses)
            => result == card ? !equalLoses : high == result > card;

        /// <summary>The rank as sites write it: A, 2 to 10, J, Q, K.</summary>
        public static string Name(int rank) => rank >= 1 && rank <= Ranks ? Names[rank - 1] : "?";

        /// <summary>The rank (1 to 13) of a name such as "A", "10" or "K", or 0 if it is not one.</summary>
        public static int Rank(string? name) => Array.IndexOf(Names, name?.Trim().ToUpperInvariant()) + 1;
    }
}
