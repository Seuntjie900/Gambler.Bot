using Gambler.Bot.Common.Games.Dice;
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

namespace Gambler.Bot.Common.Games.Crash
{
    public class CrashBet : Bet
    {

        public CrashBet()
        {
            Game = Games.Crash;
        }
        public decimal Payout { get; set; }
        public decimal Crash { get; set; }
        public long Nonce { get; set; }
        public string? ServerHash { get; set; }
        public string? ServerSeed { get; set; }
        public decimal Amount { get; set; }


        public override PlaceBet CreateRetry()
        {
            return new PlaceCrashBet(Payout, TotalAmount);
        }

        /// <summary>Won if the round reached the payout the bet cashes out at.</summary>
        public override bool GetWin(IGameConfig config)
        {
            return Crash >= Payout;
        }

        public override string ToCSV(IGameConfig gamecofig, long TotalBetsPlaced, decimal Balance)
        {
            return string.Format("{0},{1},{2},{3},{4},{5},{6},{7},{8}"
                        , TotalBetsPlaced, Crash, Payout, "N/A", GetWin(gamecofig) ? "win" : "lose", TotalAmount, Profit, Balance, Profit);
        }
    }
}
