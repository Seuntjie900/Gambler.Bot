using Gambler.Bot.Classes.Strategies;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Gambler.Bot.Strategies.Strategies.ChainReactionModels;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;

namespace Gambler.Bot.ViewModels.Strategies
{
    [EditsStrategy(typeof(Gambler.Bot.Strategies.Strategies.ChainReaction))]
    internal class ChainReactionViewModel : StartingBetViewModel<ChainReaction>
    {
        public ChainReactionViewModel(ILogger logger) : base(logger)
        {
            AddCommand = ReactiveCommand.Create(Add);
        }

        protected override decimal StartAmount { get => Strategy.StartAmount; set => Strategy.StartAmount = value; }
        protected override decimal StartChance { get => Strategy.StartChance; set => Strategy.StartChance = value; }
        protected override bool StartHigh { get => Strategy.StartHigh; set => Strategy.StartHigh = value; }

        /// <summary>The rules as shown; the strategy gets a new list of copies whenever one of them is applied.</summary>
        public ObservableCollection<ReactionRuleViewModel> Rules { get; } = new();

        public ICommand AddCommand { get; }

        /// <summary>Tells whether the bot is betting; edits then wait until the user applies them.</summary>
        internal Func<bool> IsBetting { get; set; } = () => false;

        public override void SetStrategy(BaseStrategy Strategy)
        {
            base.SetStrategy(Strategy);
            Rules.Clear();
            foreach (ReactionRule rule in this.Strategy.Rules ?? new())
                Rules.Add(new ReactionRuleViewModel(RuleDraft.Existing(rule), this, _logger));
        }

        void Add()
        {
            var rule = new ReactionRuleViewModel(RuleDraft.Added(new ReactionRule { Subject = ReactionSubject.Losses, Value = 100 }), this, _logger);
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

    /// <summary>One line of the rule list.</summary>
    internal class ReactionRuleViewModel : ViewModelBase
    {
        static readonly ReactionCondition[] CountConditions = ConditionsFor(ReactionSubject.Bets);
        static readonly ReactionCondition[] AmountConditions = ConditionsFor(ReactionSubject.Profit);

        readonly ChainReactionViewModel _owner;

        readonly RuleDraft _draft;

        // Only for editing: never the instance the strategy has, which the bot may be reading.
        ReactionRule _rule => _draft.Shown;

        public ReactionRuleViewModel(RuleDraft draft, ChainReactionViewModel owner, ILogger logger) : base(logger)
        {
            _draft = draft;
            _owner = owner;
            ApplyCommand = ReactiveCommand.Create(ApplyEdits);
            RemoveCommand = ReactiveCommand.Create(() => owner.Remove(this));
            MoveUpCommand = ReactiveCommand.Create(() => owner.Move(this, -1));
            MoveDownCommand = ReactiveCommand.Create(() => owner.Move(this, 1));
        }

        static ReactionCondition[] ConditionsFor(ReactionSubject subject)
            => Enum.GetValues<ReactionCondition>().Where(c => ReactionRule.Fits(c, subject)).ToArray();

        /// <summary>A copy of the rule for the strategy, or null if it is new and not applied yet.</summary>
        internal ReactionRule? CopyInUse() => _draft.CopyInUse();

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

        public ReactionSubject[] Subjects { get; } = Enum.GetValues<ReactionSubject>();
        public ReactionAction[] Actions { get; } = Enum.GetValues<ReactionAction>();
        public ReactionCondition[] Conditions => ReactionRule.IsAmount(_rule.Subject) ? AmountConditions : CountConditions;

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

        // The selections are nullable because a combo box clears its selection while its list changes;
        // that must not end up in the rule.
        public ReactionSubject? Subject
        {
            get => _rule.Subject;
            set
            {
                if (value is not ReactionSubject subject || subject == _rule.Subject)
                    return;
                if (!ReactionRule.Fits(_rule.Condition, subject))
                    _rule.Condition = ReactionRule.IsAmount(subject) ? ReactionCondition.GreaterThanOrEqualTo : ReactionCondition.Every;
                _rule.Subject = subject;
                Edited();
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(Conditions));
                this.RaisePropertyChanged(nameof(Condition));
                this.RaisePropertyChanged(nameof(ThresholdFormat));
            }
        }

        public ReactionCondition? Condition
        {
            get => _rule.Condition;
            set
            {
                if (value is not ReactionCondition condition || !ReactionRule.Fits(condition, _rule.Subject))
                    return;
                _rule.Condition = condition;
                Edited();
                this.RaisePropertyChanged();
            }
        }

        public decimal? Threshold
        {
            get => _rule.Threshold;
            set { _rule.Threshold = value ?? 0; Edited(); this.RaisePropertyChanged(); }
        }

        public string ThresholdFormat => ReactionRule.IsAmount(_rule.Subject) ? "0.########" : "0";

        public ReactionAction? Action
        {
            get => _rule.Action;
            set
            {
                if (value is not ReactionAction action || action == _rule.Action)
                    return;
                _draft.SetAction(action);
                Edited();
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(Value));
                this.RaisePropertyChanged(nameof(ShowValue));
            }
        }

        public decimal? Value
        {
            get => _rule.Value;
            set { _rule.Value = value ?? 0; Edited(); this.RaisePropertyChanged(); }
        }

        public bool ShowValue => ReactionRule.NeedsValue(_rule.Action);
    }
}
