using Gambler.Bot.Common.Events;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Common.Interfaces;
using Gambler.Bot.Engine.Executors;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Gambler.Bot.Engine
{
    /// <summary>
    /// Runs a strategy against locally rolled provably fair results, on copies of the strategy and
    /// bet settings, through the same <see cref="BettingPipeline"/> as live betting.
    /// </summary>
    public class Simulation
    {
        const int FlushEvery = 10000;
        private readonly ILogger? _Logger;

        public event EventHandler? OnSimulationWriting;
        public event EventHandler? OnSimulationComplete;
        public event EventHandler<BetFinisedEventArgs>? OnBetSimulated;
        public event EventHandler<Exception>? OnSimulationError;

        public string? Error { get; private set; }

        /// <summary>Why the simulation ended (bet limit, stop condition, balance too low...).</summary>
        public string? EndReason { get; private set; }

        public IProvablyFair? LuckyGenerator { get; private set; }
        public SiteDetails? Site { get; private set; }
        public BaseStrategy? DiceStrategy { get; private set; }
        public InternalBetSettings? BetSettings { get; private set; }
        public SessionStats? Stats { get; private set; }
        public Games CurrentGame { get; private set; } = Games.Dice;

        public decimal StartingBalance { get; private set; }
        public decimal Balance => _executor?.Balance ?? StartingBalance;
        public decimal Profit => Stats?.Profit ?? 0;

        /// <summary>How many bets to simulate.</summary>
        public long Bets { get; set; }
        public long TotalBetsPlaced => _session?.BetsPlaced ?? 0;

        public string? serverseed => _executor?.ServerSeed;
        public string? serverseedhash => _executor?.ServerSeedHash;
        public string? clientseed => _executor?.ClientSeed;

        readonly List<string> _pendingLines = new List<string>();
        SimulatedExecutor? _executor;
        BettingSession? _session;
        CancellationTokenSource? _cancel;
        bool _log = true;
        string _tmpFileName = "";

        public Simulation(ILogger? logger)
        {
            _Logger = logger;
        }

        public void Initialize(decimal balance,
            long bets,
            IProvablyFair luckyGenerator,
            SiteDetails site,
            BaseStrategy strategy,
            InternalBetSettings betSettings,
            string tempStorage,
            bool log)
        {
            StartingBalance = balance;
            Bets = bets;
            Site = site;
            LuckyGenerator = luckyGenerator;
            // copies, so the simulation cannot change the live bot's strategy or settings
            BetSettings = StrategyCopies.Copy(betSettings);
            DiceStrategy = StrategyCopies.Copy(strategy);
            _log = log;
            _pendingLines.Clear();
            if (_log)
            {
                _pendingLines.Add("Dice Bot Simulation,,Starting Balance,Amount of bets, Server seed,,,Client Seed");
                _pendingLines.Add(",," + balance + "," + bets + ",,,,");
                _pendingLines.Add("");
                _pendingLines.Add("Bet Number,LuckyNumber,Chance,Roll,Result,Wagered,Profit,Balance,Total Profit");
            }
            _tmpFileName = tempStorage + luckyGenerator.Random.Next() + ".csv." + Process.GetCurrentProcess().Id;
        }

        public void Start(Games startingGame)
        {
            if (DiceStrategy == null || BetSettings == null || Site == null || LuckyGenerator == null)
                throw new InvalidOperationException("Call Initialize before Start.");
            Error = null;
            EndReason = null;
            CurrentGame = startingGame;
            Stats = new SessionStats(true) { IsRunning = true };
            _executor = new SimulatedExecutor(LuckyGenerator, Site, StartingBalance);
            var context = new BettingContext(_executor, DiceStrategy, BetSettings, Stats, startingGame) { ApplyRunTimeLimit = false };
            _session = new BettingSession(context);
            _session.BetCompleted += Session_BetCompleted;
            _cancel = new CancellationTokenSource();
            if (DiceStrategy is IProgrammerMode prog)
            {
                prog.SetSimulation(true);
                prog.LoadScript();
            }
            new Thread(SimulationThread) { IsBackground = true, Name = "Simulation" }.Start();
        }

        public void StopSim() => _cancel?.Cancel();

        void SimulationThread()
        {
            try
            {
                // every executor call completes synchronously, so this runs as a plain loop
                SessionResult result = _session!.RunAsync(Bets, _cancel!.Token).GetAwaiter().GetResult();
                FinishStats();
                EndReason = result.Message;
                if (result.Reason == SessionEndReason.Error)
                    throw new InvalidOperationException(result.Message);
                WritePending();
                OnSimulationComplete?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception e)
            {
                FinishStats();
                Error = e.ToString();
                _Logger?.LogError(e, "Simulation failed");
                try { WritePending(); } catch (Exception writeError) { _Logger?.LogError(writeError, "Could not write simulation log"); }
                OnSimulationError?.Invoke(this, e);
                OnSimulationComplete?.Invoke(this, EventArgs.Empty);
            }
        }

        void FinishStats()
        {
            if (Stats is not { IsRunning: true } stats)
                return;
            stats.EndTime = DateTime.Now;
            stats.RunningTime = (long)(stats.EndTime - stats.StartTime).TotalMilliseconds;
            stats.IsRunning = false;
        }

        void Session_BetCompleted(object? sender, BetCompletedEventArgs e)
        {
            long index = e.BetNumber - 1;
            if (_log)
                _pendingLines.Add(e.Bet.ToCSV(Site!.GameSettings[e.Bet.Game.ToString()], index, Balance));
            if (index % FlushEvery == 0)
            {
                OnSimulationWriting?.Invoke(this, EventArgs.Empty);
                WritePending();
            }
            OnBetSimulated?.Invoke(this, new BetFinisedEventArgs(e.Bet));
        }

        void WritePending()
        {
            if (!_log || _pendingLines.Count == 0)
                return;
            using (StreamWriter sw = File.AppendText(_tmpFileName))
            {
                foreach (string line in _pendingLines)
                    sw.WriteLine(line);
            }
            _pendingLines.Clear();
        }

        public void GenerateSeeds() => _executor?.GenerateSeeds();

        public void Save(string newFile)
        {
            string? dir = Path.GetDirectoryName(newFile);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            File.Move(_tmpFileName, newFile);
        }

        public void MoveLog(string newLocation) => File.Move(_tmpFileName, newLocation);
        public Stream GetStream() => File.OpenRead(_tmpFileName);
        public void DeleteLog() => File.Delete(_tmpFileName);
    }
}
