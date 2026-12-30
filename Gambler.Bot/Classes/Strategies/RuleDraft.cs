using Gambler.Bot.Strategies.Strategies.ChainReactionModels;

namespace Gambler.Bot.Classes.Strategies
{
    /// <summary>
    /// A Chain Reaction rule being edited, next to the version the bot bets with. While the bot is
    /// betting, edits wait here until the user applies them, so it never bets with a half-finished rule.
    /// </summary>
    public sealed class RuleDraft
    {
        ReactionRule? _inUse;

        RuleDraft(ReactionRule shown, ReactionRule? inUse)
        {
            Shown = shown;
            _inUse = inUse;
        }

        /// <summary>For a rule the strategy already has.</summary>
        public static RuleDraft Existing(ReactionRule rule) => new(rule.Clone(), rule.Clone());

        /// <summary>For a rule the user is adding. It is not used until <see cref="Edited"/> or <see cref="Apply"/>.</summary>
        public static RuleDraft Added(ReactionRule rule) => new(rule.Clone(), null);

        /// <summary>The rule as the user sees it. Call <see cref="Edited"/> after changing it.</summary>
        public ReactionRule Shown { get; }

        /// <summary>The rule shown differs from the one in use.</summary>
        public bool Pending { get; private set; }

        /// <summary>A copy of the rule to bet with, or null for a new one that was never applied.</summary>
        public ReactionRule? CopyInUse() => _inUse?.Clone();

        /// <summary>Uses the edit straight away, or keeps it waiting while the bot is betting.</summary>
        public void Edited(bool betting)
        {
            if (betting)
                Pending = true;
            else
                Apply();
        }

        /// <summary>Uses the rule as it is shown.</summary>
        public void Apply()
        {
            _inUse = Shown.Clone();
            Pending = false;
        }

        /// <summary>
        /// Turning a rule off works at once, without its waiting edits. Turning it on uses it as it is shown.
        /// </summary>
        public void SetEnabled(bool enabled)
        {
            Shown.Enabled = enabled;
            if (enabled)
                Apply();
            else if (_inUse != null)
                _inUse.Enabled = false;
        }

        /// <summary>
        /// Changes one of the shown rule's actions. The value starts at 0 if the old one was in another unit,
        /// such as a percentage.
        /// </summary>
        public static void SetAction(ReactionStep step, ReactionAction action)
        {
            if (!ReactionRule.SameUnit(step.Action, action))
                step.Value = 0;
            step.Action = action;
        }
    }
}
