using Gambler.Bot.Classes.Strategies;
using Gambler.Bot.Strategies.Strategies.ChainReactionModels;

namespace Gambler.Bot.Tests;

public class RuleDraftTests
{
    static RuleDraft DoubleOnLoss() => RuleDraft.Existing(
        new ReactionRule(new ReactionCheck(ReactionSubject.Losses, ReactionCondition.Every, 1), new ReactionStep(ReactionAction.IncreaseBetPercent, 100)));

    static (ReactionAction, decimal) InUse(RuleDraft draft) => (draft.CopyInUse()!.Actions[0].Action, draft.CopyInUse()!.Actions[0].Value);

    [Fact]
    public void WhileBetting_EditsWaitUntilApplied()
    {
        var draft = DoubleOnLoss();

        RuleDraft.SetAction(draft.Shown.Actions[0], ReactionAction.SetBet);
        draft.Edited(betting: true);
        draft.Shown.Actions[0].Value = 0.5m;
        draft.Edited(betting: true);

        Assert.True(draft.Pending);
        Assert.Equal((ReactionAction.IncreaseBetPercent, 100m), InUse(draft));

        draft.Apply();

        Assert.False(draft.Pending);
        Assert.Equal((ReactionAction.SetBet, 0.5m), InUse(draft));
    }

    [Fact]
    public void WhileStopped_EditsAreUsedAtOnce()
    {
        var draft = DoubleOnLoss();

        draft.Shown.Actions[0].Value = 50;
        draft.Edited(betting: false);

        Assert.False(draft.Pending);
        Assert.Equal(50m, InUse(draft).Item2);
    }

    [Fact]
    public void ARuleAddedWhileBetting_IsNotUsedUntilApplied()
    {
        var draft = RuleDraft.Added(new ReactionRule());

        draft.Edited(betting: true);
        Assert.Null(draft.CopyInUse());

        draft.Apply();
        Assert.NotNull(draft.CopyInUse());
    }

    [Fact]
    public void TurningARuleOff_WorksAtOnce_WithoutItsWaitingEdits()
    {
        var draft = DoubleOnLoss();
        draft.Shown.Actions[0].Value = 7;
        draft.Edited(betting: true);

        draft.SetEnabled(false);
        Assert.True(draft.Pending);
        Assert.Equal((false, 100m), (draft.CopyInUse()!.Enabled, InUse(draft).Item2));

        draft.SetEnabled(true);
        Assert.False(draft.Pending);
        Assert.Equal((true, 7m), (draft.CopyInUse()!.Enabled, InUse(draft).Item2));
    }

    [Fact]
    public void ConditionsAndActionsAddedWhileBetting_WaitUntilApplied()
    {
        var draft = DoubleOnLoss();
        ReactionRule before = draft.CopyInUse()!;

        draft.Shown.Conditions.Add(new ReactionCheck());
        draft.Shown.Actions.Add(new ReactionStep(ReactionAction.Stop));
        draft.Shown.Match = ReactionMatch.Any;
        draft.Shown.SkipRest = true;
        draft.Edited(betting: true);
        Assert.Equivalent(before, draft.CopyInUse(), strict: true);

        draft.Apply();
        Assert.Equivalent(draft.Shown, draft.CopyInUse(), strict: true);
        // a rule the bot got before is never changed afterwards
        Assert.Single(before.Conditions);
        Assert.Single(before.Actions);
    }

    [Theory]
    [InlineData(ReactionAction.DecreaseBetPercent, 100)]
    [InlineData(ReactionAction.IncreaseChancePercent, 100)]
    [InlineData(ReactionAction.SetBet, 0)]
    [InlineData(ReactionAction.SetChance, 0)]
    [InlineData(ReactionAction.Stop, 0)]
    [InlineData(ReactionAction.AddToVariable, 0)]
    [InlineData(ReactionAction.MoveRange, 0)]
    public void ChangingTheAction_KeepsTheValueOnlyInTheSameUnit(ReactionAction action, int value)
    {
        var draft = DoubleOnLoss();

        RuleDraft.SetAction(draft.Shown.Actions[0], action);

        Assert.Equal((action, (decimal)value), (draft.Shown.Actions[0].Action, draft.Shown.Actions[0].Value));
    }
}
