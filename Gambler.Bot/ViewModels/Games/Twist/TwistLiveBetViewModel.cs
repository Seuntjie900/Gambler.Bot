using Avalonia.Threading;
using Gambler.Bot.Classes;
using Gambler.Bot.Classes.BetsPanel;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Twist;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace Gambler.Bot.ViewModels.Games.Twist
{
internal class TwistLiveBetViewModel : ViewModelBase, iLiveBet
{
public event EventHandler<ViewBetEventArgs> BetClicked;
    public ObservableCollection<TwistBet> Bets { get; set; } = new ObservableCollection<TwistBet>();

            public TwistLiveBetViewModel(ILogger logger):base(logger)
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
                Bets.Insert(0, newBet as TwistBet);
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
            }
        }
                    }
                    }
