using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Gambler.Bot.Classes.BetsPanel;
using Gambler.Bot.Classes.Strategies;
using Gambler.Bot.ViewModels.Games.Dice;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Input;
using Gambler.Bot.Common.Games;

namespace Gambler.Bot.ViewModels.Strategies
{
    [EditsStrategy(typeof(Gambler.Bot.Strategies.Strategies.Labouchere))]
    internal class LabouchereViewModel : StartingBetViewModel<Labouchere>, IHasListFile
    {
        // the amounts come from the list
        protected override bool HasStartAmount => false;
        protected override decimal StartAmount { get => 0; set { } }
        protected override decimal StartChance { get => Strategy.Chance; set => Strategy.Chance = value; }
        protected override bool StartHigh { get => Strategy.starthigh; set => Strategy.starthigh = value; }

        private ObservableCollection<LabListItem> _betList;

        public ObservableCollection<LabListItem> BetList
        {
            get { return _betList; }
            set { _betList = value; }
        }

        private int _selectedIndex;

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set { _selectedIndex = value; this.RaisePropertyChanged(); }
        }


        public LabouchereViewModel(Microsoft.Extensions.Logging.ILogger logger) : base(logger)
        {
            ListFile = new ListFile(text =>
            {
                var amounts = BetListFile.ParseAmounts(text);
                BetList.Clear();
                foreach (decimal amount in amounts)
                    BetList.Add(new LabListItem(_logger) { Item = amount });
            },
                () => BetListFile.FormatAmounts(BetList.Select(x => x.Item)),
                logger);
            MoveUpCommand = ReactiveCommand.Create<LabListItem>(item => Move(item, -1));
            MoveDownCommand = ReactiveCommand.Create<LabListItem>(item => Move(item, 1));
            RemoveCommand = ReactiveCommand.Create<LabListItem>(Remove);
            AddCommand = ReactiveCommand.Create(Add);
            OpenCommand = ReactiveCommand.CreateFromTask(ListFile.OpenAsync);
            SaveCommand = ReactiveCommand.CreateFromTask(ListFile.SaveAsync);
        }

        public override void SetStrategy(BaseStrategy Strategy)
        {
            base.SetStrategy(Strategy);
            BetList = new ObservableCollection<LabListItem>(this.Strategy.BetList.Select(x=> new LabListItem(_logger) { Item=x }));
        }
        public override void Saving()
        {
            Strategy.BetList = BetList.Select(x=>x.Item).ToList();
        }

        public ICommand MoveUpCommand { get; set; }
        public ICommand MoveDownCommand { get; set; }

        /// <summary>Moves the row of the button that was clicked, and selects it.</summary>
        void Move(LabListItem row, int by)
        {
            int from = BetList.IndexOf(row), to = from + by;
            if (from < 0 || to < 0 || to >= BetList.Count)
                return;
            BetList.Move(from, to);
            SelectedIndex = to;
        }

        public ICommand RemoveCommand { get; set; }
        void Remove(LabListItem row) => BetList.Remove(row);

        public ICommand AddCommand { get; set; }
        void Add()
        {
            // the same amount as the one it comes after, to change from there
            LabListItem previous = SelectedIndex >= 0 && SelectedIndex < BetList.Count ? BetList[SelectedIndex] : BetList.LastOrDefault();
            var added = new LabListItem(_logger) { Item = previous?.Item ?? 0.00000100m };
            int insertindex = SelectedIndex + 1;
            if (insertindex >= BetList.Count)
                BetList.Add(added);
            else
                BetList.Insert(insertindex, added);
        }

        public ListFile ListFile { get; }

        public ICommand OpenCommand { get; set; }

        public ICommand SaveCommand { get; set; }
    }

    public class LabListItem:ViewModelBase
    {
        public LabListItem(Microsoft.Extensions.Logging.ILogger logger) : base(logger)
        {
            
        }
        private decimal item;

        public decimal Item
        {
            get { return item; }
            set { item = value; this.RaisePropertyChanged(); }
        }

    }
}
