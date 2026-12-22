using Avalonia.Threading;
using Gambler.Bot.Classes;
using Gambler.Bot.Classes.BetsPanel;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Crash;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace Gambler.Bot.ViewModels.Games.Crash
{
    internal class CrashLiveBetViewModel : ViewModelBase, iLiveBet
    {
        public event EventHandler<ViewBetEventArgs> BetClicked;
        public ObservableCollection<CrashBet> Bets { get; set; } = new ObservableCollection<CrashBet>();
        
        public CrashLiveBetViewModel(ILogger logger):base(logger)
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
                Bets.Insert(0, newBet as CrashBet);
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
            }
        }
    }
}
