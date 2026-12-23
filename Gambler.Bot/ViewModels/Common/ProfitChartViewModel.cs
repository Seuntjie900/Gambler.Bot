using Avalonia.Media;
using Avalonia.Threading;
using Gambler.Bot.Classes;
using Gambler.Bot.Classes.Charts;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Gambler.Bot.ViewModels.Common
{
    public class ProfitChartViewModel : ViewModelBase
    {
        public int MaxItems { get; set; } = -1;
        RealTimeDataCollection DataPoints = new RealTimeDataCollection();

        /// <summary>What the chart shows.</summary>
        public BetChart Current { get; }

        int ChartItems = 0;
        decimal ChartProfit = 0;
        bool enabled = true;
        bool frozen;
        /// <summary>Points added while frozen, shown when the chart resumes.</summary>
        List<SimpleDataPoint> pending = new();

        /// <summary>Whether the chart is used at all. Freezing leaves this alone.</summary>
        public bool Enabled
        {
            get => enabled;
            set
            {
                enabled = value;
                this.RaisePropertyChanged();
            }
        }

        private string _freezeText = "Freeze";

        public string FreezeText
        {
            get { return _freezeText; }
            set
            {
                _freezeText = value;
                this.RaisePropertyChanged();
            }
        }

        public ProfitChartViewModel(Microsoft.Extensions.Logging.ILogger logger) : base(logger)
        {
            ResetCommand = ReactiveCommand.Create(Reset);
            FreezeCommand = ReactiveCommand.Create(ToggleFreeze);
            FreezeText = "Freeze Chart";
            Current = new BetChart("Profit over bets",
                new[] { new BetSeries("Profit", DataPoints, Colors.SteelBlue, ColourByWin: true, ShowPoints: true) }, "Profit");
        }

        public void AddPoint(decimal BetProfit, bool win)
        {
            if(Enabled)
            {
                if (UiThread.Redirect(() => AddPoint(BetProfit, win)))
                    return;
                Add(new List<SimpleDataPoint> { new SimpleDataPoint(ChartItems++, (double)(ChartProfit += BetProfit), win) });
            }
        }

        public async Task AddRange(List<decimal> points)
        {
            if(!Dispatcher.UIThread.CheckAccess())
                await Dispatcher.UIThread
                    .InvokeAsync(
                        async () =>
                        {
                            await AddRange(points);
                        });
            else
                Add(points.Select(m => new SimpleDataPoint(ChartItems++, (double)(ChartProfit += m), m > 0)).ToList());
        }

        int MaxPoints => MaxItems > 0 ? MaxItems : UISettings.Settings.ChartBets;

        /// <summary>Shows the points, or while frozen, keeps them for when the chart resumes.</summary>
        void Add(List<SimpleDataPoint> points)
        {
            if(frozen)
            {
                pending.AddRange(points);
                // older ones would be trimmed on resuming anyway
                if(pending.Count > MaxPoints)
                    pending.RemoveRange(0, pending.Count - Math.Max(0, MaxPoints));
                return;
            }
            DataPoints.AddRange(points);
            if(DataPoints.Count > MaxPoints)
                DataPoints.RemoveRangeAt(0, DataPoints.Count - Math.Max(0, MaxPoints));
        }

        public ICommand ResetCommand { get; }

        public void Reset()
        {
            bool OriginalEnabled = Enabled;
            Enabled = false;
            ChartProfit = 0;
            ChartItems = 0;
            DataPoints.Clear();
            pending.Clear();
            Enabled = OriginalEnabled;
        }


        public ICommand FreezeCommand { get; }

        private void ToggleFreeze()
        {
            frozen = !frozen;
            FreezeText = frozen ? "Resume" : "Freeze";
            if(!frozen && pending.Count > 0)
            {
                var points = pending;
                pending = new();
                Add(points);
            }
        }
    }

    
}
