using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Microsoft.Extensions.Logging;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games;
using System;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Twist;

namespace Gambler.Bot.Strategies.Strategies
{
    public class DAlembert: BaseStrategy
    {
        public override string StrategyName { get; protected set; } = "D'Alembert";
        public int AlembertStretchWin { get; set; } = 0;

        public int AlembertStretchLoss { get; set; } = 0;

        public decimal AlembertIncrementLoss { get; set; } = 0.00000100m;

        public decimal MinBet { get; set; } = 0.00000100m;

        public decimal AlembertIncrementWin { get; set; } = 0.00000100m;
        public bool High { get; set ; }
        public decimal Amount { get ; set ; }
        public decimal Chance { get ; set; } = 49.5m;
        public decimal StartChance { get; set; }

        public DAlembert(ILogger logger):base(logger)
        {
            
        }

        public DAlembert()
        {
            
        }

        public override void SetHigh(bool high)
        {
            High = high;
        }

        // the starting amount as last used, to pick up a change made while betting
        LiveSetting<decimal> _minBet;

        protected override PlaceBet NextBet(Bet PreviousBet, bool Win)
        {
            decimal Lastbet = PreviousBet.TotalAmount;
            _minBet.Follow(MinBet, ref Lastbet);
            SessionStats Stats = this.Stats;
            if (Win)
            {
                
                if ((Stats.WinStreak) % (AlembertStretchWin +1) == 0)
                {
                    Lastbet += AlembertIncrementWin;
                }
            }
            else
            {
                if ((Stats.LossStreak) % (AlembertStretchLoss + 1) == 0)
                {
                    Lastbet += AlembertIncrementLoss;
                }
            }
            if (Lastbet < MinBet)
                Lastbet = MinBet;

            return RepeatOrChangedBet(PreviousBet, Lastbet, Chance, High);
        }

       
        public override PlaceBet RunReset(Games game)
        {
            _minBet.Use(MinBet);
            UseChance(Chance);
            return CreateBet(game, MinBet, Chance, High);
        }

        
    }
}
