using Gambler.Bot.Strategies.Strategies.Abstractions;
using Gambler.Bot.Strategies.Strategies.PresetListModels;
using Microsoft.Extensions.Logging;
using System.ComponentModel;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Limbo;
using System;
using Gambler.Bot.Common.Games.Twist;

namespace Gambler.Bot.Strategies.Strategies
{
    public class PresetList: BaseStrategy
    {
        

        public override string StrategyName { get; protected set; } = "PresetList";
        int presetLevel = 0;

        public PresetList(ILogger logger) : base(logger)
        {

        }
        public PresetList()
        {
            
        }
        public BindingList<PresetDiceBet> PresetBets { get; set; } = new BindingList<PresetDiceBet>();
        public override void SetHigh(bool high)
        {
            High = high;
        }

        protected override PlaceBet NextBet(Bet PreviousBet, bool Win)
        {
            decimal Lastbet = PreviousBet.TotalAmount;
            if (Win)
            {
                switch (WinAction)
                {
                    case "Step": presetLevel += WinStep; break;
                    case "Stop": CallStop("Stop on win set in preset list."); break;
                    case "Reset": presetLevel = 0;break;

                }                
            }
            else
            {
                switch (LossAction)
                {
                    case "Step": presetLevel += LossStep; break;
                    case "Stop": CallStop("Stop on Loss set in preset list."); break;
                    case "Reset": presetLevel = 0; break;

                }                
            }
            if (presetLevel < 0)
                presetLevel = 0;
            // only past the last row, so that one is bet too
            if (presetLevel > PresetBets.Count - 1)
            {
                switch (EndAction)
                {
                    case "Step": presetLevel = StepBackFromEnd(presetLevel); break;
                    case "Stop":
                        CallStop("End of preset list reached");
                        // for a streak table that goes on without the stop
                        presetLevel = Math.Max(0, PresetBets.Count - 1);
                        break;
                    case "Reset": presetLevel = 0; break;

                }                
            }

            if (presetLevel < PresetBets.Count)
            {
                Lastbet =SetPresetValues(presetLevel);
            }
            else
            {
                CallStop("It Seems a problem has occurred with the preset list values");
            }
            // the preset's chance and direction, for whatever game was played
            return CreateBet(PreviousBet.Game, Lastbet, Chance, High);
        }

        /// <summary>Back into the list, <see cref="EndStep"/> rows at a time.</summary>
        int StepBackFromEnd(int level)
        {
            // always backward: settings saved before could have it below 0, which went on forever
            long step = Math.Max(1, Math.Abs((long)EndStep));
            long over = level - (PresetBets.Count - 1);
            return (int)Math.Max(0, level - (over + step - 1) / step * step);
        }

        public override PlaceBet RunReset(Games Game)
        {
            presetLevel = 0;
            if (PresetBets.Count == 0)
            {
                CallStop(EmptyList);
                return CreateBet(Game, 0, Chance, High);
            }
            decimal Lastbet = SetPresetValues(presetLevel);
            return CreateBet(Game, Lastbet, Chance, High);
        }

        decimal SetPresetValues(int Level)
        {
            if (PresetBets[Level] is PresetDiceBet dicebet)
            {
                Chance = dicebet.Chance ?? Chance;
                High = dicebet.High ?? High;
                High = dicebet.Switch ? !High : High;
            }
            return PresetBets[Level].Amount;


        }


        public string WinAction { get; set; } = "Step";

        public int WinStep { get; set; } = -1;

        public string LossAction { get; set; } = "Step";
        public string EndAction { get; set; } = "Stop";

        public int LossStep { get; set; } = 1;

        /// <summary>How many rows to go back after the end of the list.</summary>
        public int EndStep { get; set; } = 1;

        public bool High { get ; set ; }
        public decimal Amount { get ; set ; }
        public decimal Chance { get ; set ; } = 49.5m;
        public decimal StartChance { get ; set ; }
    }
  

}

namespace Gambler.Bot.Strategies.Strategies.PresetListModels
{
    public class PresetBet
    {
        public decimal Amount { get; set; }
    }
    public class PresetDiceBet : PresetBet
    {

        public bool? High { get; set; }
        public bool Switch { get; set; }
        public decimal? Chance { get; set; }

        /// <summary>A copy that does not change when this bet is edited.</summary>
        public PresetDiceBet Clone() => (PresetDiceBet)MemberwiseClone();
    }
}