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

        /// <summary>The rules as shown; the strategy gets a new list whenever one is added, moved or removed.</summary>
        public ObservableCollection<ReactionRuleViewModel> Rules { get; } = new();

        public ICommand AddCommand { get; }

        public override void SetStrategy(BaseStrategy Strategy)
        {
            base.SetStrategy(Strategy);
            Rules.Clear();
            foreach (ReactionRule rule in this.Strategy.Rules ?? new())
                Rules.Add(new ReactionRuleViewModel(rule, this, _logger));
        }

        void Add()
        {
            Rules.Add(new ReactionRuleViewModel(new ReactionRule { Subject = ReactionSubject.Losses, Value = 100 }, this, _logger));
            Apply();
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

        // a new list each time: the bot may be going through the old one
        void Apply() => Strategy.Rules = Rules.Select(r => r.Rule).ToList();
    }

    /// <summary>One line of the rule list.</summary>
    internal class ReactionRuleViewModel : ViewModelBase
    {
        static readonly ReactionCondition[] CountConditions = ConditionsFor(ReactionSubject.Bets);
        static readonly ReactionCondition[] AmountConditions = ConditionsFor(ReactionSubject.Profit);

        public ReactionRuleViewModel(ReactionRule rule, ChainReactionViewModel owner, ILogger logger) : base(logger)
        {
            Rule = rule;
            RemoveCommand = ReactiveCommand.Create(() => owner.Remove(this));
            MoveUpCommand = ReactiveCommand.Create(() => owner.Move(this, -1));
            MoveDownCommand = ReactiveCommand.Create(() => owner.Move(this, 1));
        }

        static ReactionCondition[] ConditionsFor(ReactionSubject subject)
            => Enum.GetValues<ReactionCondition>().Where(c => ReactionRule.Fits(c, subject)).ToArray();

        public ReactionRule Rule { get; }

        public ICommand RemoveCommand { get; }
        public ICommand MoveUpCommand { get; }
        public ICommand MoveDownCommand { get; }

        public ReactionSubject[] Subjects { get; } = Enum.GetValues<ReactionSubject>();
        public ReactionAction[] Actions { get; } = Enum.GetValues<ReactionAction>();
        public ReactionCondition[] Conditions => ReactionRule.IsAmount(Rule.Subject) ? AmountConditions : CountConditions;

        public bool Enabled
        {
            get => Rule.Enabled;
            set { Rule.Enabled = value; this.RaisePropertyChanged(); }
        }

        // The selections are nullable because a combo box clears its selection while its list changes;
        // that must not end up in the rule.
        public ReactionSubject? Subject
        {
            get => Rule.Subject;
            set
            {
                if (value is not ReactionSubject subject || subject == Rule.Subject)
                    return;
                if (!ReactionRule.Fits(Rule.Condition, subject))
                    Rule.Condition = ReactionRule.IsAmount(subject) ? ReactionCondition.GreaterThanOrEqualTo : ReactionCondition.Every;
                Rule.Subject = subject;
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(Conditions));
                this.RaisePropertyChanged(nameof(Condition));
                this.RaisePropertyChanged(nameof(ThresholdFormat));
            }
        }

        public ReactionCondition? Condition
        {
            get => Rule.Condition;
            set
            {
                if (value is not ReactionCondition condition || !ReactionRule.Fits(condition, Rule.Subject))
                    return;
                Rule.Condition = condition;
                this.RaisePropertyChanged();
            }
        }

        public decimal? Threshold
        {
            get => Rule.Threshold;
            set { Rule.Threshold = value ?? 0; this.RaisePropertyChanged(); }
        }

        public string ThresholdFormat => ReactionRule.IsAmount(Rule.Subject) ? "0.########" : "0";

        public ReactionAction? Action
        {
            get => Rule.Action;
            set
            {
                if (value is not ReactionAction action)
                    return;
                Rule.Action = action;
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(ShowValue));
            }
        }

        public decimal? Value
        {
            get => Rule.Value;
            set { Rule.Value = value ?? 0; this.RaisePropertyChanged(); }
        }

        public bool ShowValue => ReactionRule.NeedsValue(Rule.Action);
    }
}
