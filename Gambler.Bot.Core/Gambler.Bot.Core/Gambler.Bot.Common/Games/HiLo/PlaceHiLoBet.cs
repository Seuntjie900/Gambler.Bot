using System;
using System.Linq;

namespace Gambler.Bot.Common.Games.HiLo
{
    /// <summary>
    /// A high/low card bet of one guess: deal a card, guess whether the next one is higher or lower,
    /// and cash out if that is right. The site class plays the whole round.
    /// </summary>
    public class PlaceHiLoBet : PlaceBet
    {
        /// <summary>Guess high when true, low when false.</summary>
        public bool High { get; set; }

        /// <summary>
        /// The chance to win in percent. Cards only allow 1 to 12 winning ranks out of 13, so the bet
        /// is placed at the closest of those; see <see cref="WinningRanks"/>.
        /// </summary>
        public decimal Chance { get; set; }

        /// <summary>How many of the 13 ranks win: what <see cref="Chance"/> comes to in cards.</summary>
        public int WinningRanks => HiLoCards.WinningRanks(Chance);

        public PlaceHiLoBet(decimal amount, bool high, decimal chance)
        {
            Amount = amount;
            High = high;
            Chance = chance;
            Game = Games.HiLo;
        }
    }
}
