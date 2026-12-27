using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Gambler.Bot.Strategies.Strategies.PresetListModels;
using Gambler.Bot.Classes.BetsPanel;
using Gambler.Bot.Classes.Strategies;
using Gambler.Bot.ViewModels.Games.Dice;
using ReactiveUI;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows.Input;
using Gambler.Bot.Common.Games;

namespace Gambler.Bot.ViewModels.Strategies
{
    [EditsStrategy(typeof(Gambler.Bot.Strategies.Strategies.PresetList))]
    public class PresetListViewModel : ViewModelBase, IStrategy, IHasListFile
    {
        public string[] Options { get; set; } = new string[] { "Step","Reset","Stop" };
        
        public string OnLossAction 
        { 
            get=>Strategy.LossAction; set 
            {
                Strategy.LossAction = value;
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(ShowLossSteps));
            } 
        }
        public string OnWinAction
        {
            get => Strategy.WinAction; set
            {
                Strategy.WinAction = value;
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(ShowWinSteps));
            }
        }
        public string OnFinishAction
        {
            get => Strategy.EndAction; set
            {
                Strategy.EndAction = value;
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(ShowFinishSteps));
            }
        }

        public static string[] StepDirections { get; } = { "StepsForward", "StepsBackward" };

        // the strategy has one number, below 0 to go back; the panel has the number and the direction apart
        bool lossBack, winBack;

        public int LossSteps { get => Math.Abs(Strategy.LossStep); set => SetLossStep(value, lossBack); }
        public string LossDirection { get => StepDirections[lossBack ? 1 : 0]; set => SetLossStep(LossSteps, value == StepDirections[1]); }
        public int WinSteps { get => Math.Abs(Strategy.WinStep); set => SetWinStep(value, winBack); }
        public string WinDirection { get => StepDirections[winBack ? 1 : 0]; set => SetWinStep(WinSteps, value == StepDirections[1]); }

        /// <summary>After the end of the list it only makes sense to go back, by at least one row.</summary>
        public int FinishSteps
        {
            get => Math.Max(1, Math.Abs(Strategy.EndStep));
            set { Strategy.EndStep = Math.Max(1, value); this.RaisePropertyChanged(); }
        }

        void SetLossStep(int steps, bool back)
        {
            lossBack = back;
            Strategy.LossStep = back ? -Math.Abs(steps) : Math.Abs(steps);
            this.RaisePropertyChanged(nameof(LossSteps));
            this.RaisePropertyChanged(nameof(LossDirection));
        }

        void SetWinStep(int steps, bool back)
        {
            winBack = back;
            Strategy.WinStep = back ? -Math.Abs(steps) : Math.Abs(steps);
            this.RaisePropertyChanged(nameof(WinSteps));
            this.RaisePropertyChanged(nameof(WinDirection));
        }

        public bool ShowLossSteps { get => OnLossAction=="Step"; }
        public bool ShowWinSteps { get => OnWinAction == "Step"; }
        public bool ShowFinishSteps { get => OnFinishAction == "Step"; }

        private PresetList _strategy;

        public PresetList Strategy
        {
            get { return _strategy; }
            set { _strategy = value; this.RaisePropertyChanged(); }
        }
        private Bot.Common.Games.Games _game;

        private ObservableCollection<PresetDiceBet> _betList;

        public ObservableCollection<PresetDiceBet> BetList
        {
            get { return _betList; }
            set { _betList = value; }
        }

        public Bot.Common.Games.Games Game
        {
            get { return _game; }
            set { _game = value; this.RaisePropertyChanged(); }
        }
        private int _selectedIndex;

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set { _selectedIndex = value; this.RaisePropertyChanged(); }
        }

        public PresetListViewModel(Microsoft.Extensions.Logging.ILogger logger) : base(logger)
        {
            ListFile = new ListFile(text =>
            {
                var bets = BetListFile.ParsePresets(text);
                BetList.Clear();
                foreach (PresetDiceBet bet in bets)
                    BetList.Add(bet);
            },
                () => BetListFile.FormatPresets(BetList),
                logger);
            MoveUpCommand = ReactiveCommand.Create<PresetDiceBet>(bet => Move(bet, -1));
            MoveDownCommand = ReactiveCommand.Create<PresetDiceBet>(bet => Move(bet, 1));
            RemoveCommand = ReactiveCommand.Create<PresetDiceBet>(Remove);
            AddCommand = ReactiveCommand.Create(Add);
            OpenCommand = ReactiveCommand.CreateFromTask(ListFile.OpenAsync);
            SaveCommand = ReactiveCommand.CreateFromTask(ListFile.SaveAsync);
        }

        public ICommand AddCommand { get; set; }
        void Add()
        {
            // the same bet as the one it comes after, to change from there
            PresetDiceBet previous = SelectedIndex >= 0 && SelectedIndex < BetList.Count ? BetList[SelectedIndex] : BetList.LastOrDefault();
            PresetDiceBet added = previous?.Clone() ?? new PresetDiceBet { Amount = 0.00000100m, Chance = 49.5m };
            int insertindex = SelectedIndex + 1;
            if (insertindex >= BetList.Count)
                BetList.Add(added);
            else
                BetList.Insert(insertindex, added);
        }

        public void GameChanged(Bot.Common.Games.Games newGame, IGameConfig config)
        {
           
        }

        private void Notify2_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(e.PropertyName))
                return;
            object value = sender.GetType().GetProperty(e.PropertyName).GetValue(sender);
            switch (e.PropertyName)
            {
                case "Amount":
                    Strategy.Amount = (decimal)value;
                    break;
                case "Chance":
                    Strategy.Chance = (decimal)value;
                    break;
            }
        }

        public void SetStrategy(BaseStrategy Strategy)
        {
            if (Strategy == null)
                throw new ArgumentNullException();
            if (!(Strategy is PresetList mart))
                throw new ArgumentException("Must be martingale to use thise viewmodel");

            this.Strategy = mart;
            lossBack = mart.LossStep < 0;
            winBack = mart.WinStep <= 0;
            BetList = new ObservableCollection<PresetDiceBet>(mart.PresetBets.Select(b => b.Clone()));
           
        }
        public void Saving()
        {
            // copies: the bot may be betting from this list while the user edits or opens another
            Strategy.PresetBets = new BindingList<PresetDiceBet>(BetList.Select(b => b.Clone()).ToList());
        }
        public bool TopAlign()
        {
            return true;
        }

        public ICommand MoveUpCommand { get; set; }
        public ICommand MoveDownCommand { get; set; }

        /// <summary>Moves the row of the button that was clicked, and selects it.</summary>
        void Move(PresetDiceBet row, int by)
        {
            int from = BetList.IndexOf(row), to = from + by;
            if (from < 0 || to < 0 || to >= BetList.Count)
                return;
            BetList.Move(from, to);
            SelectedIndex = to;
        }

        public ICommand RemoveCommand { get; set; }
        void Remove(PresetDiceBet row) => BetList.Remove(row);

        public ListFile ListFile { get; }

        public ICommand OpenCommand { get; set; }

        public ICommand SaveCommand { get; set; }
        public void Dispose()
        {
            
        }
    }
}
