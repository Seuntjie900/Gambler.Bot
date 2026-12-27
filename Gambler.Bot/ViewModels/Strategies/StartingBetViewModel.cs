using Gambler.Bot.Classes.BetsPanel;
using Gambler.Bot.Classes.Strategies;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.RangeDice;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Gambler.Bot.ViewModels.Games.Dice;
using Gambler.Bot.ViewModels.Games.RangeDice;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.ComponentModel;

namespace Gambler.Bot.ViewModels.Strategies
{
    /// <summary>
    /// Base for the editors of strategies that begin from one bet. It shows the current game's bet
    /// panel and keeps the strategy's starting bet the same as what the panel shows.
    /// </summary>
    internal abstract class StartingBetViewModel<TStrategy> : ViewModelBase, IStrategy where TStrategy : BaseStrategy
    {
        protected StartingBetViewModel(ILogger logger) : base(logger)
        {
        }

        private TStrategy _strategy;

        public TStrategy Strategy
        {
            get { return _strategy; }
            set { _strategy = value; this.RaisePropertyChanged(); }
        }

        private iPlaceBet _placeBetVM;

        /// <summary>The bet panel of the current game, or null if the game has none.</summary>
        public iPlaceBet PlaceBetVM
        {
            get { return _placeBetVM; }
            private set { _placeBetVM = value; this.RaisePropertyChanged(); }
        }

        private Bot.Common.Games.Games _game;

        public Bot.Common.Games.Games Game
        {
            get { return _game; }
            set { _game = value; this.RaisePropertyChanged(); }
        }

        /// <summary>The strategy's own settings for the starting bet.</summary>
        protected abstract decimal StartAmount { get; set; }
        protected abstract decimal StartChance { get; set; }
        protected abstract bool StartHigh { get; set; }

        /// <summary>False if the strategy gets its amounts elsewhere, so the panel should not ask for one.</summary>
        protected virtual bool HasStartAmount => true;

        const decimal DefaultChance = 49.5m;

        public virtual void SetStrategy(BaseStrategy Strategy)
        {
            ArgumentNullException.ThrowIfNull(Strategy);
            this.Strategy = Strategy as TStrategy
                ?? throw new ArgumentException($"Must be {typeof(TStrategy).Name} to use this viewmodel");
            ShowStartingBet(PlaceBetVM);
        }

        public void GameChanged(Bot.Common.Games.Games newGame, IGameConfig config)
        {
            Game = newGame;
            iPlaceBet panel = iPlaceBet.GetFromGame(newGame, _logger);
            if (panel != null)
                panel.GameSettings = config;
            ShowStartingBet(panel);
            PlaceBetVM = panel;
        }

        /// <summary>Fills the panel in from the strategy, and has the strategy follow it from then on.</summary>
        void ShowStartingBet(iPlaceBet panel)
        {
            if (PlaceBetVM is INotifyPropertyChanged old)
                old.PropertyChanged -= Panel_PropertyChanged;
            if (Strategy != null)
            {
                // settings saved before there was a default: nothing can be bet at no chance
                if (StartChance <= 0)
                    StartChance = DefaultChance;
                if (panel is DicePlaceBetViewModel dice)
                {
                    dice.ShowAmount = HasStartAmount;
                    if (HasStartAmount)
                        dice.Amount = StartAmount;
                    dice.HighChecked = StartHigh;
                    dice.Chance = StartChance;
                }
                else if (panel is RangeDicePlaceBetViewModel range)
                {
                    range.ShowAmount = HasStartAmount;
                    if (HasStartAmount)
                        range.Amount = StartAmount;
                    if (Strategy.StartRange != null)
                        range.SetRange(Strategy.StartRange);
                    else
                        Strategy.StartRange = range.CreateBet();
                }
            }
            if (panel is INotifyPropertyChanged current)
                current.PropertyChanged += Panel_PropertyChanged;
        }

        private void Panel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (Strategy == null)
                return;
            if (sender is DicePlaceBetViewModel dice)
            {
                switch (e.PropertyName)
                {
                    case nameof(dice.Amount):
                        if (HasStartAmount)
                            StartAmount = dice.Amount;
                        break;
                    case nameof(dice.Chance):
                        StartChance = dice.Chance;
                        break;
                    case nameof(dice.HighChecked):
                        StartHigh = dice.HighChecked;
                        break;
                }
            }
            else if (sender is RangeDicePlaceBetViewModel range)
            {
                switch (e.PropertyName)
                {
                    case nameof(range.Amount):
                        if (HasStartAmount)
                            StartAmount = range.Amount;
                        break;
                    case nameof(range.Type):
                    case nameof(range.Min):
                    case nameof(range.Max):
                    case nameof(range.Min2):
                    case nameof(range.Max2):
                        Strategy.StartRange = range.CreateBet();
                        break;
                }
            }
        }

        public virtual void Saving()
        {
        }

        public bool TopAlign() => true;

        public void Dispose()
        {
            if (PlaceBetVM is INotifyPropertyChanged panel)
                panel.PropertyChanged -= Panel_PropertyChanged;
            _placeBetVM = null;
        }
    }
}
