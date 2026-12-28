using Avalonia;
using Avalonia.Platform.Storage;
using Gambler.Bot.Classes;
using Gambler.Bot.Classes.Strategies;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Gambler.Bot.Strategies.Strategies.ChainReactionModels;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Gambler.Bot.ViewModels.Strategies
{
    [EditsStrategy(typeof(Gambler.Bot.Strategies.Strategies.ChainReaction))]
    internal class ChainReactionViewModel : StartingBetViewModel<ChainReaction>
    {
        public ChainReactionViewModel(ILogger logger) : base(logger)
        {
            AddCommand = ReactiveCommand.Create(Add);
            LoadSampleCommand = ReactiveCommand.CreateFromTask(LoadSample);
            ExportCommand = ReactiveCommand.CreateFromTask(Export);
        }

        protected override decimal StartAmount { get => Strategy.StartAmount; set => Strategy.StartAmount = value; }
        protected override decimal StartChance { get => Strategy.StartChance; set => Strategy.StartChance = value; }
        protected override bool StartHigh { get => Strategy.StartHigh; set => Strategy.StartHigh = value; }

        /// <summary>The rules as shown; the strategy gets a new list of copies whenever one of them is applied.</summary>
        public ObservableCollection<ReactionRuleViewModel> Rules { get; } = new();

        public ICommand AddCommand { get; }

        public ReactionSample[] Samples { get; } = Enum.GetValues<ReactionSample>();

        ReactionSample? _selectedSample;

        public ReactionSample? SelectedSample
        {
            get => _selectedSample;
            set { _selectedSample = value; this.RaisePropertyChanged(); }
        }

        public ICommand LoadSampleCommand { get; }

        /// <summary>Saves the rules as a Lua script. The view shows the file picker.</summary>
        public ICommand ExportCommand { get; }

        public Interaction<FilePickerSaveOptions, string?> SaveFileInteraction { get; } = new();

        static string Text(string key)
            => Application.Current?.TryGetResource("Localization.Strategy.ChainReaction." + key, null, out object? text) == true && text is string s ? s : key;

        /// <summary>Tells whether the bot is betting; edits then wait until the user applies them.</summary>
        internal Func<bool> IsBetting { get; set; } = () => false;

        public override void SetStrategy(BaseStrategy Strategy)
        {
            base.SetStrategy(Strategy);
            Show(this.Strategy.Rules ?? new());
        }

        void Show(List<ReactionRule> rules)
        {
            Rules.Clear();
            foreach (ReactionRule rule in rules)
                Rules.Add(new ReactionRuleViewModel(RuleDraft.Existing(rule), this, _logger));
        }

        /// <summary>
        /// Replaces the rules with the chosen sample, after asking. Also while the bot is betting it is used
        /// at once: with the old rules gone and the new ones waiting, the bot would bet without any.
        /// </summary>
        async Task LoadSample()
        {
            if (SelectedSample is not ReactionSample sample)
                return;
            if (Rules.Count > 0 && await MessageBox.Show(Text("Sample.Replace"), Text("Sample.Load"), MessageBoxButtons.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;
            Show(ReactionSamples.Create(sample, StartAmount));
            Apply();
        }

        async Task Export()
        {
            try
            {
                string? file = await SaveFileInteraction.Handle(new FilePickerSaveOptions
                {
                    Title = Text("Export"),
                    DefaultExtension = ".lua",
                    ShowOverwritePrompt = true,
                    FileTypeChoices = new[] { new FilePickerFileType("Lua") { Patterns = new[] { "*.lua" } }, FilePickerFileTypes.All },
                    SuggestedFileName = "ChainReaction.lua",
                });
                if (file == null)
                    return;
                // the rules as shown, also those that still wait to be applied
                var shown = new ChainReaction
                {
                    StartAmount = StartAmount,
                    StartChance = StartChance,
                    StartHigh = StartHigh,
                    StartRange = Strategy.StartRange,
                    Rules = Rules.Select(r => r.CopyShown()).ToList(),
                };
                await File.WriteAllTextAsync(file, ReactionScript.ToLua(shown));
                await MessageBox.Show(Text("Export.Done"), Text("Export"), MessageBoxButtons.OK, MessageBoxImage.Information);
            }
            catch (Exception e)
            {
                _logger?.LogError(e, "Saving the rules as a script failed");
                await MessageBox.Show($"{Text("Export.Failed")} {e.Message}", Text("Export"), MessageBoxButtons.OK, MessageBoxImage.Error);
            }
        }

        void Add()
        {
            var rule = new ReactionRuleViewModel(RuleDraft.Added(new ReactionRule(
                new ReactionCheck(ReactionSubject.Losses, ReactionCondition.Every, 1), new ReactionStep(ReactionAction.IncreaseBetPercent, 100))), this, _logger);
            Rules.Add(rule);
            rule.Edited();
        }

        internal void Remove(ReactionRuleViewModel rule)
        {
            Rules.Remove(rule);
            Apply();
        }

        internal void Move(ReactionRuleViewModel rule, int by)
        {
            int from = Rules.IndexOf(rule);
            int to = from + by;
            if (from < 0 || to < 0 || to >= Rules.Count)
                return;
            Rules.Move(from, to);
            Apply();
        }

        /// <summary>
        /// Gives the strategy the rules to bet with, without the edits that still wait. A new list with
        /// new copies each time: the bot may be going through the old ones.
        /// </summary>
        internal void Apply() => Strategy.Rules = Rules.Select(r => r.CopyInUse()).OfType<ReactionRule>().ToList();

        /// <summary>Uses every rule as it is shown.</summary>
        public override void Saving()
        {
            foreach (ReactionRuleViewModel rule in Rules)
                rule.TakeOver();
            Apply();
        }
    }

    /// <summary>One rule of the list.</summary>
    internal class ReactionRuleViewModel : ViewModelBase
    {
        readonly ChainReactionViewModel _owner;

        readonly RuleDraft _draft;

        // Only for editing: never the instance the strategy has, which the bot may be reading.
        ReactionRule _rule => _draft.Shown;

        public ReactionRuleViewModel(RuleDraft draft, ChainReactionViewModel owner, ILogger logger) : base(logger)
        {
            _draft = draft;
            _owner = owner;
            Conditions = new(_rule.Conditions.Select(c => new ReactionCheckViewModel(c, this, logger)));
            Actions = new(_rule.Actions.Select(a => new ReactionStepViewModel(a, this, logger)));
            ApplyCommand = ReactiveCommand.Create(ApplyEdits);
            RemoveCommand = ReactiveCommand.Create(() => owner.Remove(this));
            MoveUpCommand = ReactiveCommand.Create(() => owner.Move(this, -1));
            MoveDownCommand = ReactiveCommand.Create(() => owner.Move(this, 1));
            AddConditionCommand = ReactiveCommand.Create(AddCondition);
            AddActionCommand = ReactiveCommand.Create(AddAction);
        }

        /// <summary>A copy of the rule for the strategy, or null if it is new and not applied yet.</summary>
        internal ReactionRule? CopyInUse() => _draft.CopyInUse();

        /// <summary>A copy of the rule as the user sees it.</summary>
        internal ReactionRule CopyShown() => _rule.Clone();

        /// <summary>The bot does not use what is shown until the user applies it.</summary>
        public bool IsPending => _draft.Pending;

        /// <summary>Uses the change now, or once the user applies it if the bot is betting.</summary>
        internal void Edited()
        {
            _draft.Edited(_owner.IsBetting());
            if (!_draft.Pending)
                _owner.Apply();
            this.RaisePropertyChanged(nameof(IsPending));
        }

        /// <summary>Uses the rule as it is shown, once the owner gives the strategy its rules.</summary>
        internal void TakeOver()
        {
            _draft.Apply();
            this.RaisePropertyChanged(nameof(IsPending));
        }

        void ApplyEdits()
        {
            TakeOver();
            _owner.Apply();
        }

        public ICommand ApplyCommand { get; }

        public ICommand RemoveCommand { get; }
        public ICommand MoveUpCommand { get; }
        public ICommand MoveDownCommand { get; }
        public ICommand AddConditionCommand { get; }
        public ICommand AddActionCommand { get; }

        public ObservableCollection<ReactionCheckViewModel> Conditions { get; }
        public ObservableCollection<ReactionStepViewModel> Actions { get; }

        public ReactionMatch[] Matches { get; } = Enum.GetValues<ReactionMatch>();

        public bool HasSeveralConditions => Conditions.Count > 1;
        public bool HasSeveralActions => Actions.Count > 1;

        void AddCondition()
        {
            var condition = new ReactionCheck(ReactionSubject.Profit, ReactionCondition.GreaterThanOrEqualTo, 0);
            _rule.Conditions.Add(condition);
            Conditions.Add(new ReactionCheckViewModel(condition, this, _logger));
            ConditionsChanged();
        }

        internal void Remove(ReactionCheckViewModel condition)
        {
            // a rule without conditions would never react
            if (!HasSeveralConditions || !Conditions.Remove(condition))
                return;
            _rule.Conditions.Remove(condition.Condition);
            ConditionsChanged();
        }

        void ConditionsChanged()
        {
            Edited();
            this.RaisePropertyChanged(nameof(HasSeveralConditions));
        }

        void AddAction()
        {
            var action = new ReactionStep(ReactionAction.ResetBet);
            _rule.Actions.Add(action);
            Actions.Add(new ReactionStepViewModel(action, this, _logger));
            ActionsChanged();
        }

        internal void Remove(ReactionStepViewModel action)
        {
            if (!HasSeveralActions || !Actions.Remove(action))
                return;
            _rule.Actions.Remove(action.Step);
            ActionsChanged();
        }

        void ActionsChanged()
        {
            Edited();
            this.RaisePropertyChanged(nameof(HasSeveralActions));
        }

        public bool Enabled
        {
            get => _rule.Enabled;
            set
            {
                _draft.SetEnabled(value);
                _owner.Apply();
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(IsPending));
            }
        }

        public bool SkipRest
        {
            get => _rule.SkipRest;
            set { _rule.SkipRest = value; Edited(); this.RaisePropertyChanged(); }
        }

        // Selections are nullable because a combo box clears its selection while its list changes;
        // that must not end up in the rule.
        public ReactionMatch? Match
        {
            get => _rule.Match;
            set
            {
                if (value is not ReactionMatch match || match == _rule.Match)
                    return;
                _rule.Match = match;
                Edited();
                this.RaisePropertyChanged();
            }
        }
    }

    /// <summary>One condition of a rule.</summary>
    internal class ReactionCheckViewModel : ViewModelBase
    {
        static readonly ReactionCondition[] CountConditions = ConditionsFor(ReactionSubject.Bets);
        static readonly ReactionCondition[] AmountConditions = ConditionsFor(ReactionSubject.Profit);

        readonly ReactionRuleViewModel _rule;

        public ReactionCheckViewModel(ReactionCheck condition, ReactionRuleViewModel rule, ILogger logger) : base(logger)
        {
            Condition = condition;
            _rule = rule;
            RemoveCommand = ReactiveCommand.Create(() => rule.Remove(this));
        }

        static ReactionCondition[] ConditionsFor(ReactionSubject subject)
            => Enum.GetValues<ReactionCondition>().Where(c => ReactionRule.Fits(c, subject)).ToArray();

        internal ReactionCheck Condition { get; }

        public ICommand RemoveCommand { get; }

        public ReactionSubject[] Subjects { get; } = Enum.GetValues<ReactionSubject>();
        public ReactionCondition[] Comparisons => ReactionRule.IsCount(Condition.Subject) ? CountConditions : AmountConditions;

        public ReactionSubject? Subject
        {
            get => Condition.Subject;
            set
            {
                if (value is not ReactionSubject subject || subject == Condition.Subject)
                    return;
                if (!ReactionRule.Fits(Condition.Condition, subject))
                    Condition.Condition = ReactionRule.IsCount(subject) ? ReactionCondition.Every : ReactionCondition.GreaterThanOrEqualTo;
                Condition.Subject = subject;
                _rule.Edited();
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(Comparisons));
                this.RaisePropertyChanged(nameof(Comparison));
                this.RaisePropertyChanged(nameof(ThresholdFormat));
                this.RaisePropertyChanged(nameof(ShowVariable));
            }
        }

        public ReactionCondition? Comparison
        {
            get => Condition.Condition;
            set
            {
                if (value is not ReactionCondition condition || condition == Condition.Condition || !ReactionRule.Fits(condition, Condition.Subject))
                    return;
                Condition.Condition = condition;
                _rule.Edited();
                this.RaisePropertyChanged();
            }
        }

        public decimal? Threshold
        {
            get => Condition.Threshold;
            set { Condition.Threshold = value ?? 0; _rule.Edited(); this.RaisePropertyChanged(); }
        }

        public string ThresholdFormat => ReactionRule.IsCount(Condition.Subject) ? "0" : "0.########";

        public string? Variable
        {
            get => Condition.Variable;
            set { Condition.Variable = value ?? ""; _rule.Edited(); this.RaisePropertyChanged(); }
        }

        public bool ShowVariable => Condition.Subject == ReactionSubject.Variable;
    }

    /// <summary>One action of a rule.</summary>
    internal class ReactionStepViewModel : ViewModelBase
    {
        readonly ReactionRuleViewModel _rule;

        public ReactionStepViewModel(ReactionStep step, ReactionRuleViewModel rule, ILogger logger) : base(logger)
        {
            Step = step;
            _rule = rule;
            RemoveCommand = ReactiveCommand.Create(() => rule.Remove(this));
        }

        internal ReactionStep Step { get; }

        public ICommand RemoveCommand { get; }

        public ReactionAction[] Actions { get; } = Enum.GetValues<ReactionAction>();

        public ReactionAction? Action
        {
            get => Step.Action;
            set
            {
                if (value is not ReactionAction action || action == Step.Action)
                    return;
                RuleDraft.SetAction(Step, action);
                // the box must not cut off a value that may be below 0 now, nor keep one that may not
                if (!ReactionRule.CanBeNegative(action) && Step.Value < 0)
                    Step.Value = 0;
                _rule.Edited();
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(Minimum));
                this.RaisePropertyChanged(nameof(Value));
                this.RaisePropertyChanged(nameof(ShowValue));
                this.RaisePropertyChanged(nameof(ShowVariable));
            }
        }

        public decimal Minimum => ReactionRule.CanBeNegative(Step.Action) ? decimal.MinValue : 0;

        public decimal? Value
        {
            get => Step.Value;
            set { Step.Value = value ?? 0; _rule.Edited(); this.RaisePropertyChanged(); }
        }

        public bool ShowValue => ReactionRule.NeedsValue(Step.Action);

        public string? Variable
        {
            get => Step.Variable;
            set { Step.Variable = value ?? ""; _rule.Edited(); this.RaisePropertyChanged(); }
        }

        public bool ShowVariable => ReactionRule.NeedsVariable(Step.Action);
    }
}
