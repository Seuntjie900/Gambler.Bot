using Gambler.Bot.Classes.BetsPanel;
using Gambler.Bot.Common.Games.HiLo;
using Gambler.Bot.ViewModels.Games.Dice;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;

namespace Gambler.Bot.ViewModels.Games.HiLo
{
    /// <summary>
    /// A high/low bet, picked by how many of the 13 ranks win. The chance, payout and profit shown are
    /// what the cards really give, which is the closest there is to <see cref="DicePlaceBetViewModel.Chance"/>.
    /// </summary>
    public class HiLoPlaceBetViewModel : DicePlaceBetViewModel
    {
        public override event EventHandler<PlaceBetEventArgs> PlaceBet;

        public HiLoPlaceBetViewModel(ILogger logger) : base(logger)
        {
            PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(Amount) or nameof(Chance) or nameof(HighChecked) or nameof(GameSettings))
                {
                    this.RaisePropertyChanged(nameof(WinningRanks));
                    this.RaisePropertyChanged(nameof(StartCard));
                    this.RaisePropertyChanged(nameof(WinningCards));
                    this.RaisePropertyChanged(nameof(CardChance));
                    this.RaisePropertyChanged(nameof(CardPayout));
                    this.RaisePropertyChanged(nameof(CardProfit));
                }
            };
        }

        public override Bot.Common.Games.Games Game => Bot.Common.Games.Games.HiLo;

        bool EqualLoses => (GameSettings as HiLoConfig)?.EqualLoses ?? false;

        int Card => HiLoCards.StartCard(WinningRanks, HighChecked, EqualLoses);

        /// <summary>How many of the 13 ranks win, from 1 to 12.</summary>
        public int WinningRanks
        {
            get => HiLoCards.WinningRanks(Chance);
            set
            {
                if (value != WinningRanks)
                    Chance = Math.Round(HiLoCards.Chance(value), 2);
            }
        }

        /// <summary>The card the bet guesses from.</summary>
        public string StartCard => HiLoCards.Name(Card);

        /// <summary>The cards that win, e.g. "8 - K (6 / 13)".</summary>
        public string WinningCards
        {
            get
            {
                int first = HighChecked ? HiLoCards.Ranks - WinningRanks + 1 : 1;
                int last = first + WinningRanks - 1;
                string cards = first == last ? HiLoCards.Name(first) : $"{HiLoCards.Name(first)} - {HiLoCards.Name(last)}";
                return $"{cards} ({WinningRanks} / {HiLoCards.Ranks})";
            }
        }

        public decimal CardChance => HiLoCards.Chance(WinningRanks);

        public decimal CardPayout => (100m - (GameSettings?.Edge ?? 1)) / CardChance;

        public decimal CardProfit => Amount * CardPayout - Amount;

        protected override void Bet(bool High)
        {
            PlaceBet?.Invoke(this, new PlaceBetEventArgs(new PlaceHiLoBet(Amount, High, Chance)));
        }
    }
}
