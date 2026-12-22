using Avalonia.Threading;
using Gambler.Bot.Classes.BetsPanel;
using Gambler.Bot.Classes;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Gambler.Bot.ViewModels.Games
{
    internal class GenericLiveBetViewModel : ViewModelBase, iLiveBet
    {
        public event EventHandler<ViewBetEventArgs> BetClicked;
        public ObservableCollection<Bet> Bets { get; set; } = new ObservableCollection<Bet>();

        public GenericLiveBetViewModel(ILogger logger) : base(logger)
        {

        }

        public void AddBet(Bet newBet)
        {
            if (UiThread.Redirect(() => AddBet(newBet)))
                return;
            try
            {
                while (Bets.Count > UISettings.Settings.LiveBets + 1)
                    Bets.RemoveAt(Bets.Count - 1);
                Bets.Insert(0, newBet);
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
            }
        }
    }
}