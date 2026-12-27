using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Gambler.Bot.Classes.BetsPanel;
using Gambler.Bot.Classes.Strategies;
using Gambler.Bot.ViewModels.Games.Dice;
using ReactiveUI;
using System;
using System.ComponentModel;
using System.Collections.Generic;
using Gambler.Bot.Helpers;
using Gambler.Bot.Common.Games;

namespace Gambler.Bot.ViewModels.Strategies
{
    [EditsStrategy(typeof(Gambler.Bot.Strategies.Strategies.Martingale))]
    internal class MartingaleViewModel : StartingBetViewModel<Martingale>
    {
        protected override decimal StartAmount { get => Strategy.MinBet; set => Strategy.MinBet = value; }
        protected override decimal StartChance { get => Strategy.BaseChance; set => Strategy.BaseChance = value; }
        protected override bool StartHigh { get => Strategy.starthigh; set => Strategy.starthigh = value; }

        public List<MartingaleMultiplierMode> MultiplierModes { get; set; }

        public decimal? Multiplier 
        { 
            get => Strategy?.BaseMultiplier; 
            set 
            { 
                Strategy.BaseMultiplier = value??2; 
                this.RaisePropertyChanged(nameof(Multiplier)); 
                this.RaisePropertyChanged(nameof(PercIncrease)); 
            } 
        }
        public decimal? PercIncrease 
        { 
            get => Multiplier*100m-100m; 
            set 
            { 
                Multiplier = ((value ?? 1) + 100m)/100m; 
            } 
        }
        public decimal? WinMultiplier
        {
            get => Strategy?.WinBaseMultiplier;
            set
            {
                Strategy.WinBaseMultiplier = value ?? 2;
                this.RaisePropertyChanged(nameof(WinMultiplier));
                this.RaisePropertyChanged(nameof(WinPercIncrease));
            }
        }
        public decimal? WinPercIncrease
        {
            get => WinMultiplier * 100m - 100m;
            set
            {
                WinMultiplier = ((value ?? 1) + 100m) / 100m;
            }
        }

        public MartingaleMultiplierMode MultiMode {  get=>Strategy.MultiplierMode; set { Strategy.MultiplierMode = value; this.RaisePropertyChanged(nameof(MultiMode)); this.RaisePropertyChanged(nameof(ShowMax)); this.RaisePropertyChanged(nameof(ShowModifier)); } }
        public MartingaleMultiplierMode WinMultiMode { get => Strategy.WinMultiplierMode; set { Strategy.WinMultiplierMode = value; this.RaisePropertyChanged(nameof(WinMultiMode)); this.RaisePropertyChanged(nameof(ShowWinMax)); this.RaisePropertyChanged(nameof(ShowWinModifier)); } }

        public bool ShowMax { get => Strategy.MultiplierMode == MartingaleMultiplierMode.Max; }
        
        public bool ShowModifier {  get => Strategy.MultiplierMode == MartingaleMultiplierMode.Variable || Strategy.MultiplierMode == MartingaleMultiplierMode.ChangeOnce; }

        public bool ShowWinMax { get => Strategy.WinMultiplierMode == MartingaleMultiplierMode.Max; }

        public bool ShowWinModifier { get => Strategy.WinMultiplierMode == MartingaleMultiplierMode.Variable || Strategy.WinMultiplierMode == MartingaleMultiplierMode.ChangeOnce; }

        public override void SetStrategy(BaseStrategy Strategy)
        {
            // settings saved before have the old defaults, a chance and a multiplier, as the amount to bet
            if (Strategy is Martingale { EnableChangeWinStreak: false, ChangeWinStreakTo: 49.5m } win)
                win.ChangeWinStreakTo = new Martingale().ChangeWinStreakTo;
            if (Strategy is Martingale { EnableChangeLoseStreak: false, ChangeLoseStreakTo: 1m } loss)
                loss.ChangeLoseStreakTo = new Martingale().ChangeLoseStreakTo;
            base.SetStrategy(Strategy);
        }

        public MartingaleViewModel(Microsoft.Extensions.Logging.ILogger logger) : base(logger)
        {
            MultiplierModes = new List<MartingaleMultiplierMode>();
            foreach (MartingaleMultiplierMode x in Enum.GetValues(typeof(MartingaleMultiplierMode)))
            {
                MultiplierModes.Add(x);
            }
        }
    }
}
