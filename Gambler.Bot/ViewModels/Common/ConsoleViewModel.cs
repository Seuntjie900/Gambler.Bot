using Avalonia.Threading;
using Gambler.Bot.Classes;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections.Generic;

namespace Gambler.Bot.ViewModels.Common
{
    public class ConsoleViewModel: ViewModelBase
    {
        const int MaxCommands = 100;

        private IProgrammerMode strat;

        public IProgrammerMode Strategy
        {
            get { return strat; }
            set { strat = value; this.RaisePropertyChanged(); this.RaisePropertyChanged(nameof(IsEnabled)); }
        }

        /// <summary>Whether there is a script to run commands in.</summary>
        public bool IsEnabled { get => Strategy != null; }

        private string command = "";

        public string Command
        {
            get { return command; }
            set { command = value; this.RaisePropertyChanged(); }
        }

        readonly List<string> previousCommands = new();
        // the previous command that is shown; their number while it is a new one
        int shownCommand;

        // written to from any thread, so only used under a lock on itself, as is showing
        readonly Queue<string> lines = new();
        bool showing;

        public ConsoleViewModel(ILogger logger):base(logger)
        {
        }

        string historyString = "";
        /// <summary>Everything written to the console, as far as it is kept.</summary>
        public string HistoryString
        {
            get => historyString;
            private set { historyString = value; this.RaisePropertyChanged(); this.RaisePropertyChanged(nameof(IsEmpty)); }
        }

        public bool IsEmpty => HistoryString.Length == 0;

        /// <summary>Writes a line. Scripts and the bot call this from the betting thread.</summary>
        public void AddLine(string line)
        {
            lock (lines)
            {
                lines.Enqueue(line ?? "");
                while (lines.Count > Math.Max(1, UISettings.Settings.ConsoleLines))
                    lines.Dequeue();
                if (showing)
                    return;
                showing = true;
            }
            // scripts can write many lines at once: they are shown together, and betting doesn't wait for it
            Dispatcher.UIThread.Post(ShowLines, DispatcherPriority.Background);
        }

        void ShowLines()
        {
            string text;
            lock (lines)
            {
                showing = false;
                text = string.Join(Environment.NewLine, lines);
            }
            HistoryString = text;
        }

        public void Clear()
        {
            lock (lines)
                lines.Clear();
            ShowLines();
        }

        public void ExecuteCommand()
        {
            var toRun = Command;
            if (Strategy == null || string.IsNullOrWhiteSpace(toRun))
                return;
            AddLine(">> " + toRun);
            if (previousCommands.Count == 0 || previousCommands[^1] != toRun)
                previousCommands.Add(toRun);
            if (previousCommands.Count > MaxCommands)
                previousCommands.RemoveAt(0);
            shownCommand = previousCommands.Count;
            Command = "";
            try
            {
                Strategy.ExecuteCommand(toRun);
            }
            catch (Exception e)
            {
                _logger?.LogError(e, "Console command failed");
                AddLine(e.Message);
            }
        }

        /// <summary>Shows the command before or after the one shown. After the last one comes an empty line.</summary>
        public void NavigateCommand(bool Up)
        {
            if (previousCommands.Count == 0)
                return;
            shownCommand = Math.Clamp(shownCommand + (Up ? -1 : 1), 0, previousCommands.Count);
            Command = shownCommand < previousCommands.Count ? previousCommands[shownCommand] : "";
        }
    }
}
