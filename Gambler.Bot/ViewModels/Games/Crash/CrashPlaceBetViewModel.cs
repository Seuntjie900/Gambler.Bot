using Gambler.Bot.Classes.BetsPanel;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.ViewModels.Games.Dice;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Windows.Input;

namespace Gambler.Bot.ViewModels.Games.Crash
{
    public class CrashPlaceBetViewModel :DicePlaceBetViewModel
    {
        public override event EventHandler<PlaceBetEventArgs> PlaceBet;
        public CrashPlaceBetViewModel(ILogger logger) : base(logger)
        {
        }
        public override Bot.Common.Games.Games Game => Bot.Common.Games.Games.Crash;
        protected override bool KeepsPayout => true;
        protected override void Bet(bool High)
        {
            PlaceBet?.Invoke(this, new PlaceBetEventArgs(new PlaceCrashBet(Payout, Amount)));
        }
    }
}
