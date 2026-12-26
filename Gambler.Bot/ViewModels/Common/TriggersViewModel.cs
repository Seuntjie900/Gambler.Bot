using Gambler.Bot.Classes;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Strategies.Helpers;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows.Input;

namespace Gambler.Bot.ViewModels.Common
{
    public class TriggersViewModel : ViewModelBase
    {
        /// <summary>The stats people use most, shown first.</summary>
        static readonly string[] FirstStats =
        {
            "SessionStats.Profit", "SiteStats.Balance", "SessionStats.Bets", "SessionStats.Wins", "SessionStats.Losses",
            "SessionStats.WinStreak", "SessionStats.LossStreak", "SessionStats.CurrentProfit", "SessionStats.Wagered",
            "SessionStats.ProfitSinceLastReset", "SessionStats.MaxProfit", "SessionStats.MinProfit",
        };

        /// <summary>Numbers that mean nothing to a user: ids, the bot's own bookkeeping.</summary>
        static readonly string[] HiddenStats =
        {
            "SessionStats.SessionStatsId", "SessionStats.laststreakwin", "SessionStats.laststreaklose", "SessionStats.winsAtLastReset",
        };

        static readonly IReadOnlyList<string> UsableStats = typeof(SessionStats).GetProperties().Concat(typeof(SiteStats).GetProperties())
            .Where(p => (Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType) is var type && (type == typeof(long) || type == typeof(int) || type == typeof(decimal)))
            .Select(p => $"{p.DeclaringType!.Name}.{p.Name}")
            .Except(HiddenStats)
            .OrderBy(name => Array.IndexOf(FirstStats, name) is var i and >= 0 ? i : int.MaxValue)
            .ThenBy(name => name)
            .ToList();

        public TriggersViewModel(ILogger logger) : base(logger)
        {
            RemoveCommand = ReactiveCommand.Create<Trigger>(Remove);
            AddCommand = ReactiveCommand.Create(Add);
        }

        /// <summary>Whether these are the app's notifications, instead of the triggers of the bet settings.</summary>
        public bool Notifications { get; set; }

        public IReadOnlyList<string> Properties { get; private set; } = UsableStats;
        public IReadOnlyList<TriggerComparison> Comparisons { get; } = new[]
        {
            TriggerComparison.LargerOrEqualTo, TriggerComparison.SmallerOrEqualTo, TriggerComparison.LargerThan,
            TriggerComparison.SmallerThan, TriggerComparison.Equals, TriggerComparison.Modulus,
        };
        public IReadOnlyList<CompareAgainst> Againsts { get; } = Enum.GetValues<CompareAgainst>();
        public IReadOnlyList<TriggerAction> Actions => Notifications ? TriggerTexts.NotificationActions : TriggerTexts.BetActions;

        private ObservableCollection<Trigger>? triggers;

        public ObservableCollection<Trigger>? Triggers
        {
            get { return triggers; }
            protected set { triggers = value; this.RaisePropertyChanged(); }
        }

        public void SetTriggers(ObservableCollection<Trigger>? triggers)
        {
            SelectedTrigger = null;
            // hidden stats that are in use anyway can still be seen
            Properties = UsableStats.Concat((triggers ?? new()).SelectMany(t => new[] { t.TriggerProperty, t.Target, t.ValueProperty }).Where(TriggerTexts.IsStat))
                .Distinct().ToList();
            this.RaisePropertyChanged(nameof(Properties));
            Triggers = triggers;
        }

        private Trigger? selectedTrigger;

        public Trigger? SelectedTrigger
        {
            get { return selectedTrigger; }
            set
            {
                if (selectedTrigger == value)
                    return;
                if (selectedTrigger != null)
                    selectedTrigger.PropertyChanged -= SelectedTrigger_PropertyChanged;
                selectedTrigger = value;
                if (selectedTrigger != null)
                    selectedTrigger.PropertyChanged += SelectedTrigger_PropertyChanged;
                this.RaisePropertyChanged();
                RefreshEditor();
            }
        }

        private void SelectedTrigger_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Trigger.TargetType))
                FitTarget(SelectedTrigger!);
            RefreshEditor();
        }

        /// <summary>The target is a number or the name of a stat, in the same text: one is of no use as the other.</summary>
        static void FitTarget(Trigger trigger)
        {
            if (trigger.TargetType == CompareAgainst.Value)
            {
                if (!decimal.TryParse(trigger.Target, out _))
                    trigger.Target = "0";
            }
            else if (!TriggerTexts.IsStat(trigger.Target))
                trigger.Target = null!;
        }

        void RefreshEditor()
        {
            foreach (var name in new[]
            {
                nameof(ShowEditor), nameof(StatName), nameof(TargetNumber), nameof(TargetStat), nameof(SelectedAction), nameof(AmountStat),
                nameof(ShowTargetNumber), nameof(ShowTargetPercentage), nameof(ShowTargetStat),
                nameof(ShowAmount), nameof(ShowAmountStat), nameof(ShowAmountPercentage), nameof(ShowAmountNumber), nameof(ShowDestination), nameof(IsIncomplete),
            })
                this.RaisePropertyChanged(name);
        }

        // The lists below can't show everything a trigger may hold, and then report that nothing is chosen. That must not
        // clear the trigger, so only real choices are passed on.

        /// <summary>The stat the trigger watches.</summary>
        public string? StatName
        {
            get => SelectedTrigger?.TriggerProperty;
            set { if (SelectedTrigger != null && value != null) SelectedTrigger.TriggerProperty = value; }
        }

        public string? TargetStat
        {
            get => ShowTargetStat ? SelectedTrigger!.Target : null;
            set { if (ShowTargetStat && value != null) SelectedTrigger!.Target = value; }
        }

        public decimal? TargetNumber
        {
            get => decimal.TryParse(SelectedTrigger?.Target, out decimal number) ? number : 0;
            set { if (ShowTargetNumber && value != null) SelectedTrigger!.Target = value.Value.ToString("0.########"); }
        }

        public TriggerAction? SelectedAction
        {
            get => SelectedTrigger != null && Actions.Contains(SelectedTrigger.Action) ? SelectedTrigger.Action : null;
            set { if (SelectedTrigger != null && value != null) SelectedTrigger.Action = value.Value; }
        }

        public string? AmountStat
        {
            get => SelectedTrigger?.ValueProperty;
            set { if (ShowAmountStat && value != null) SelectedTrigger!.ValueProperty = value; }
        }

        public bool ShowEditor => SelectedTrigger != null;
        public bool ShowTargetNumber => SelectedTrigger?.TargetType == CompareAgainst.Value;
        public bool ShowTargetPercentage => SelectedTrigger?.TargetType == CompareAgainst.Percentage;
        public bool ShowTargetStat => SelectedTrigger != null && !ShowTargetNumber;
        public bool ShowAmount => SelectedTrigger != null && TriggerTexts.HasAmount(SelectedTrigger.Action);
        public bool ShowAmountPercentage => ShowAmount && SelectedTrigger!.ValueType == CompareAgainst.Percentage;
        public bool ShowAmountStat => ShowAmount && SelectedTrigger!.ValueType != CompareAgainst.Value;
        public bool ShowAmountNumber => ShowAmount && SelectedTrigger!.ValueType != CompareAgainst.Property;
        public bool ShowDestination => SelectedTrigger != null && TriggerTexts.HasDestination(SelectedTrigger.Action);
        /// <summary>Something the selected trigger needs isn't filled in.</summary>
        public bool IsIncomplete => SelectedTrigger != null && !TriggerTexts.IsComplete(SelectedTrigger, Notifications);

        public ICommand RemoveCommand { get; }

        void Remove(Trigger trigger)
        {
            if (Triggers == null || trigger == null)
                return;
            if (SelectedTrigger == trigger)
                SelectedTrigger = null;
            Triggers.Remove(trigger);
        }

        public ICommand AddCommand { get; }

        /// <summary>Adds a trigger that is complete, but off until the user has made it what they want.</summary>
        void Add()
        {
            if (Triggers == null)
                return;
            var trigger = new Trigger
            {
                TriggerProperty = FirstStats[0],
                Comparison = TriggerComparison.LargerOrEqualTo,
                Target = "0",
                Action = Actions[0],
            };
            Triggers.Add(trigger);
            SelectedTrigger = trigger;
        }
    }
}
