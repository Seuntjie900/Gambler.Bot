using Gambler.Bot.Classes;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.ViewModels.Games.Crash;
using Gambler.Bot.ViewModels.Games.Dice;
using Gambler.Bot.ViewModels.Games.HiLo;
using Gambler.Bot.ViewModels.Games.Limbo;
using Gambler.Bot.ViewModels.Games.RangeDice;
using Gambler.Bot.ViewModels.Games.Twist;
using Microsoft.Extensions.Logging;
using System;
using static IronPython.Modules._ast;

namespace Gambler.Bot.Classes.BetsPanel
{
    public interface iLiveBet
    {
        void AddBet(Bet newBet);
        event EventHandler<ViewBetEventArgs> BetClicked;

    }

    public interface iPlaceBet
    {
        public Games Game { get; }
        event EventHandler<PlaceBetEventArgs> PlaceBet;
        public IGameConfig GameSettings { get; set; }
        void BetCommand();

        public static iPlaceBet GetFromGame(Games game, ILogger logger)
        {
            switch (game)
            {
                
                case Bot.Common.Games.Games.Roulette:
                case Bot.Common.Games.Games.Plinko:
                    break;
                case
                    Bot.Common.Games.Games.Dice:

                    {
                        return ViewModelFactory.Current.Create<DicePlaceBetViewModel>();
                        break;
                    }
                case
                Bot.Common.Games.Games.Twist:

                    {
                        return ViewModelFactory.Current.Create<TwistPlaceBetViewModel>();
                        break;
                    }
                case
                    Bot.Common.Games.Games.Limbo:
                    return ViewModelFactory.Current.Create<LimboPlaceBetViewModel>();
                    break;
                case Bot.Common.Games.Games.Crash:
                    return ViewModelFactory.Current.Create<CrashPlaceBetViewModel>();
                case Bot.Common.Games.Games.HiLo:
                    return ViewModelFactory.Current.Create<HiLoPlaceBetViewModel>();
                case Bot.Common.Games.Games.RangeDice:
                    return ViewModelFactory.Current.Create<RangeDicePlaceBetViewModel>();
                    break;
            }
            return null;
       
        }
    }

    public interface iBetResult
    {

    }

    public class ViewBetEventArgs : EventArgs
    {
        public Bet BetToView { get; set; }
        public ViewBetEventArgs(Bet bettoview)
        {
            this.BetToView = bettoview;
        }
    }
    public class PlaceBetEventArgs : EventArgs
    {
        public PlaceBet NewBet { get; set; }
        public PlaceBetEventArgs(PlaceBet NewBet)
        {
            this.NewBet = NewBet;
        }
    }

}
