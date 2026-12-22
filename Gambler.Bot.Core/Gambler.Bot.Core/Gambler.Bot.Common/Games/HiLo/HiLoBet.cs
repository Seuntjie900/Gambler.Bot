using Gambler.Bot.Common.Games.Dice;
using System;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;

namespace Gambler.Bot.Common.Games.HiLo
{
    public class HiLoBet : Bet
    {
        public HiLoBet()
        {
            Game = Games.HiLo;
        }

        /// <summary>Guessed high when true, low when false.</summary>
        public bool High { get; set; }
        /// <summary>The chance to win in percent.</summary>
        public decimal Chance { get; set; }
        /// <summary>The rank guessed from, 1 (ace) to 13 (king).</summary>
        public int Card { get; set; }
        /// <summary>The rank drawn, 1 (ace) to 13 (king).</summary>
        public int Result { get; set; }
        public long Nonce { get; set; }
        public string? ServerHash { get; set; }
        public string? ServerSeed { get; set; }
        public string? ClientSeed { get; set; }

        [NotMapped]
        public string CardName => HiLoCards.Name(Card);
        [NotMapped]
        public string ResultName => HiLoCards.Name(Result);

        public override PlaceBet CreateRetry()
        {
            return new PlaceHiLoBet(TotalAmount, High, Chance);
        }

        public override bool GetWin(IGameConfig config)
        {
            return HiLoCards.Wins(Card, Result, High, (config as HiLoConfig)?.EqualLoses ?? false);
        }

        public override string ToCSV(IGameConfig gamecofig, long TotalBetsPlaced, decimal Balance)
        {
            return string.Format("{0},{1},{2},{3},{4},{5},{6},{7},{8}"
                        , TotalBetsPlaced, ResultName, Chance, (High ? ">" : "<") + CardName, GetWin(gamecofig) ? "win" : "lose", TotalAmount, Profit, Balance, Profit);
        }
    }
}
