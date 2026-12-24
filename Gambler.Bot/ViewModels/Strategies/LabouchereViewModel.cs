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
            set { _selectedIndex = value; }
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
            MoveUpCommand = ReactiveCommand.Create(MoveUp);
            MoveDownCommand = ReactiveCommand.Create(MoveDown);
            RemoveCommand = ReactiveCommand.Create(Remove);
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
        void MoveUp()
        {
            if (SelectedIndex >0)
            {
                int tmpindex = SelectedIndex;
                LabListItem tmp = BetList[tmpindex - 1];
                BetList[tmpindex - 1] = BetList[tmpindex];
                BetList[tmpindex] = tmp;
                SelectedIndex = tmpindex;
            }
        }

        public ICommand MoveDownCommand { get; set; }
        void MoveDown()
        {
            if (SelectedIndex<BetList.Count-1)
            {
                int tmpindex = SelectedIndex;
                LabListItem tmp = BetList[tmpindex];
                BetList[tmpindex] = BetList[tmpindex + 1];
                BetList[tmpindex + 1] = tmp;
                SelectedIndex = tmpindex;
            }
        }

        public ICommand RemoveCommand { get; set; }
        void Remove()
        {
            BetList.RemoveAt(SelectedIndex);
        }

        public ICommand AddCommand { get; set; }
        void Add()
        {
            int insertindex = SelectedIndex + 1;
            if (insertindex >= BetList.Count)
                BetList.Add(new LabListItem(_logger) { Item = 0 });
            else
                BetList.Insert(SelectedIndex+1, new LabListItem(_logger) { Item = 0 });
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
