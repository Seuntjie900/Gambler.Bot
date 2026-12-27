using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Gambler.Bot.Classes;
using Gambler.Bot.Common.Events;
using Gambler.Bot.Common.Games;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Gambler.Bot.ViewModels.Common
{
    public class SimulationViewModel:ViewModelBase
    {
        
        public event EventHandler<CanSimulateEventArgs> CanStart;
        Stopwatch SimTimer = new Stopwatch();
        private ProfitChartViewModel chrt;

        public ProfitChartViewModel Chart
        {
            get { return chrt; }
            set { chrt = value; }
        }


        private AutoBet bot;

        public AutoBet Bot
        {
            get { return bot; }
            set { bot = value; Game = bot?.CurrentGame ?? Gambler.Bot.Common.Games.Games.Dice; }
        }


        private Gambler.Bot.Engine.Simulation simulation;

        public Gambler.Bot.Engine.Simulation CurrentSimulation
        {
            get { return simulation; }
            set { simulation = value; }
        }

        private SessionStatsViewModel statsViewModel;

        public SessionStatsViewModel Stats
        {
            get { return statsViewModel; }
            set { statsViewModel = value; }
        }

        private decimal startingBalance=1;

        public decimal StartingBalance
        {
            get { return startingBalance; }
            set { startingBalance = value; this.RaisePropertyChanged(); }
        }

        private long numberOfBets=1000000;

        public long NumberOfBets
        {
            get { return numberOfBets; }
            set { numberOfBets = value; this.RaisePropertyChanged(); }
        }

        private decimal progress;

        public decimal Progress
        {
            get { return progress; }
            set { progress = value; this.RaisePropertyChanged(); }
        }

        public decimal Balance { get => CurrentSimulation?.Balance ?? StartingBalance; }
        public TimeSpan TimeRunning { get; set; }
        public TimeSpan ProjectedTime { get; set; }
        public TimeSpan ProjectedRemaining { get; set; }

        public string TimeRunningText => TimeText(TimeRunning);
        // guesses, so only while it runs
        public string ProjectedText => Running ? TimeText(ProjectedTime) : "-";
        public string RemainingText => Running ? TimeText(ProjectedRemaining) : "-";

        // made when the simulation places its first bet
        public string? ServerSeed => CurrentSimulation?.serverseed;
        public string? ServerSeedHash => CurrentSimulation?.serverseedhash;
        public string? ClientSeed => CurrentSimulation?.clientseed;

        string TimeText(TimeSpan time) => CurrentSimulation == null ? "-" : time.Days > 0 ? time.ToString(@"d\d\ hh\:mm\:ss") : time.ToString(@"hh\:mm\:ss");

        /// <summary>What the simulation is doing, or how it ended.</summary>
        public string Status
        {
            get
            {
                var sim = CurrentSimulation;
                if (sim == null)
                    return Loc.Text("Common.Simulation.Ready");
                string placed = sim.TotalBetsPlaced.ToString("n0"), of = sim.Bets.ToString("n0");
                if (Running)
                    return Loc.Text("Common.Simulation.Running", placed, of);
                if (sim.Error == null && sim.TotalBetsPlaced >= sim.Bets)
                    return Loc.Text("Common.Simulation.Finished", placed);
                // the error itself is shown above
                string reason = sim.Error != null ? null : stopClicked ? Loc.Text("Stop.Button") : Loc.Message(sim.EndReason);
                return Loc.Text("Common.Simulation.Ended", placed, of) + (string.IsNullOrWhiteSpace(reason) ? "" : ": " + reason);
            }
        }

        bool stopClicked;
        /// <summary>Whether the last simulation wrote its bets to a file, so there is something to save.</summary>
        bool logged;

        public Gambler.Bot.Common.Games.Games Game { get; set; }

        public SimulationViewModel(ILogger logger):base(logger)
        {
           StartCommand = ReactiveCommand.Create(Start);
            StopCommand = ReactiveCommand.Create(Stop);
            SaveCommand = ReactiveCommand.CreateFromTask(SaveBets);
            Stats = ViewModelFactory.Current.Create<SessionStatsViewModel>();
            Stats.CanReset = false; // they belong to the simulation, which starts with new ones
            Chart = ViewModelFactory.Current.Create<ProfitChartViewModel>();
            Chart.Enabled = false;
            Chart.MaxItems = 10000;
        }

        private bool canSave;

        public bool CanSave
        {
            get { return canSave; }
            set { canSave = value; this.RaisePropertyChanged(); }
        }

        private bool log=true;

        public bool Log
        {
            get { return log; }
            set { log = value; this.RaisePropertyChanged(); }
        }

        private bool running;

        public bool Running
        {
            get { return running; }
            set { running = value; this.RaisePropertyChanged(); this.RaisePropertyChanged(nameof(NotRunning)); }
        }

        public bool NotRunning
        {
            get { return !Running; }            
        }

        public ICommand StopCommand { get; }
        public void Stop()
        {
            stopClicked = Running;
            CurrentSimulation?.StopSim();
        }

        private string error;

        public string Error
        {
            get { return error; }
            set { error = value; this.RaisePropertyChanged(); this.RaisePropertyChanged(nameof(showError)); }
        }
        public bool showError { get => !string.IsNullOrWhiteSpace(Error); }

        public ICommand StartCommand { get; }
        void Start()
        {
            var args = new CanSimulateEventArgs() { CanSimulate = true };
            CanStart?.Invoke(this, args);
            if (!args.CanSimulate)
            {
                Error = Loc.Text("Common.Simulation.Busy");
                return;
            }
            if (Running )
            {
                Error = Loc.Text("Common.Simulation.AlreadyRunning");
                
                return;
            }
            Error = "";
            try
            {
                stopClicked = false;
                logged = Log;
                CurrentSimulation = bot.InitializeSim(startingBalance, NumberOfBets, "tmp.csv", Log);

                CanSave = false;
                CurrentSimulation.OnSimulationWriting += CurrentSimulation_OnSimulationWriting;
                CurrentSimulation.OnSimulationComplete += CurrentSimulation_OnSimulationComplete;
                CurrentSimulation.OnSimulationError += CurrentSimulation_OnSimulationError;
                CurrentSimulation.OnBetSimulated += CurrentSimulation_OnBetSimulated;
                SimTimer.Start();
                Running = true;
                CanSave = false;
                // before the simulation starts adding to them
                Bets.Clear();
                Chart.Reset();
                CurrentSimulation.Start(Game);
                Stats.Stats = CurrentSimulation.Stats;
                Progress = 0;
                TimeRunning = ProjectedTime = ProjectedRemaining = TimeSpan.Zero;
                ProgressChanged();
            }
            catch (Exception e)
            {
                Running = false;
                SimTimer.Stop();
                SimTimer.Reset();
                Error = Loc.Text("Common.Simulation.StartFailed", e.Message);
            }
        }

        private void CurrentSimulation_OnSimulationError(object? sender, Exception e)
        {
            if (!Dispatcher.UIThread.CheckAccess())
                Dispatcher.UIThread.Post(() => CurrentSimulation_OnSimulationError(sender, e));
            else
            {
                Error = Loc.Text("Common.Simulation.Failed", e.Message);
            }
        }
        /// <summary>Profits not on the chart yet. They go there in batches, as each trip to the UI thread is slow.</summary>
        List<decimal> Bets = new List<decimal>();
        DateTime LastCheck = DateTime.Today;
        long counter = 0;
        private void CurrentSimulation_OnBetSimulated(object? sender, BetFinisedEventArgs e)
        {
            if (e?.NewBet == null)
                return;

            if (chrt.Enabled)
            {
                Bets.Add(e.NewBet.Profit);
                if (Bets.Count >= 100)
                    ChartBets();
            }
            else
                Bets.Clear();
            if (simulation.TotalBetsPlaced % 10000 == 0 || (DateTime.Now - LastCheck).Seconds >=1)
            {
                LastCheck = DateTime.Now;
                UpdateStats();
                ChartBets();
            }
        }

        /// <summary>Moves the waiting bets to the chart. Call it from the simulation's thread.</summary>
        void ChartBets()
        {
            if (Bets.Count == 0)
                return;
            chrt.AddRange(Bets).Wait();
            Bets.Clear();
        }

        private void CurrentSimulation_OnSimulationComplete(object? sender, EventArgs e)
        {
            // the last bets, too few to fill a batch
            ChartBets();
            Finished();
        }

        void Finished()
        {
            if (!Dispatcher.UIThread.CheckAccess())
                Dispatcher.UIThread.Invoke(Finished);
            else
            {

                SimTimer.Stop();
                Gambler.Bot.Engine.Simulation tmp = CurrentSimulation;
                Stats.StatsUpdated(tmp.Stats);
                long ElapsedMilliseconds = SimTimer.ElapsedMilliseconds;
                if ((decimal)tmp.Bets != 0)
                {
                    Progress = (decimal)tmp.TotalBetsPlaced / (decimal)tmp.Bets;
                    if (Progress != 0)
                    {
                        decimal totaltime = ElapsedMilliseconds / Progress;
                        TimeRunning = TimeSpan.FromMilliseconds(ElapsedMilliseconds);
                        ProjectedTime = TimeSpan.FromMilliseconds((double)totaltime);
                        ProjectedRemaining = TimeSpan.FromMilliseconds((double)totaltime - ElapsedMilliseconds);
                    }
                }

                Running = false;
                SimTimer.Reset();
                CanSave = logged;
                ProgressChanged();
            }
        }

        /// <summary>Shows how far the simulation is.</summary>
        void ProgressChanged()
        {
            foreach (string name in new[] { nameof(Progress), nameof(Balance), nameof(Status), nameof(TimeRunningText), nameof(ProjectedText), nameof(RemainingText), nameof(ServerSeed), nameof(ServerSeedHash), nameof(ClientSeed) })
                this.RaisePropertyChanged(name);
        }

        void UpdateStats()
        {
            if (!Dispatcher.UIThread.CheckAccess())
                Dispatcher.UIThread.Invoke(UpdateStats);
            else
            {
                Gambler.Bot.Engine.Simulation tmp = CurrentSimulation;
                //Console.WriteLine("Simulation Progress: " + tmp.TotalBetsPlaced + " bets of " + tmp.Bets);

                if (tmp.TotalBetsPlaced > 0)
                {
                    long ElapsedMilliseconds = SimTimer.ElapsedMilliseconds;
                    progress = (decimal)tmp.TotalBetsPlaced / (decimal)tmp.Bets;

                    decimal totaltime = ElapsedMilliseconds / Progress;
                    TimeRunning = TimeSpan.FromMilliseconds(ElapsedMilliseconds);
                    ProjectedTime = TimeSpan.FromMilliseconds((double)totaltime);
                    ProjectedRemaining = TimeSpan.FromMilliseconds((double)totaltime - ElapsedMilliseconds);

                    ProgressChanged();
                    Stats.StatsUpdated(CurrentSimulation.Stats);
                }
            }
        }

        private void CurrentSimulation_OnSimulationWriting(object? sender, EventArgs e)
        {
            
            
        }

        public ICommand SaveCommand { get; }
        public Interaction<FilePickerSaveOptions, string?> SaveFileInteraction { get; } = new();

        async Task SaveBets()
        {
            var simulated = CurrentSimulation;
            string? path = await SaveFileInteraction.Handle(new FilePickerSaveOptions
            {
                DefaultExtension = ".csv",
                ShowOverwritePrompt = true,
                FileTypeChoices = new List<FilePickerFileType> { new FilePickerFileType(Loc.Text("Common.RollVerify.Csv")) { Patterns = new List<string> { "*.csv" } } },
                Title = Loc.Text("Common.Simulation.SaveBets"),
                SuggestedFileName = $"Simulation-{Bot?.SiteName}-{DateTime.Now:yyMMdd-HHmm}.csv"
            });
            if (path == null)
                return;
            try
            {
                // a copy, so the bets can be saved again
                using Stream from = simulated.GetStream();
                using Stream to = File.Create(path);
                await from.CopyToAsync(to);
                Error = "";
            }
            catch (Exception e)
            {
                _logger?.LogError(e, "Could not save the simulated bets");
                Error = Loc.Text("Common.Simulation.SaveFailed", e.Message);
            }
        }

        public void Save(string path)
        {
            CurrentSimulation.MoveLog(path);
        }
        
    }
    public class CanSimulateEventArgs : EventArgs
    {
        public bool CanSimulate { get; set; }
    }
}
