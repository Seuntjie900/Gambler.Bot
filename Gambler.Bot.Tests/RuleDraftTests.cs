using Gambler.Bot.Classes.Strategies;
using Gambler.Bot.Strategies.Strategies.ChainReactionModels;

namespace Gambler.Bot.Tests;

public class RuleDraftTests
{
    static RuleDraft DoubleOnLoss() => RuleDraft.Existing(new ReactionRule
    {
        Subject = ReactionSubject.Losses,
        Action = ReactionAction.IncreaseBetPercent,
        Value = 100,
    });

    [Fact]
    public void WhileBetting_EditsWaitUntilApplied()
    {
        var draft = DoubleOnLoss();

        draft.SetAction(ReactionAction.SetBet);
        draft.Edited(betting: true);
        draft.Shown.Value = 0.5m;
        draft.Edited(betting: true);

        Assert.True(draft.Pending);
        Assert.Equal((ReactionAction.IncreaseBetPercent, 100m), (draft.CopyInUse()!.Action, draft.CopyInUse()!.Value));

        draft.Apply();

        Assert.False(draft.Pending);
        Assert.Equal((ReactionAction.SetBet, 0.5m), (draft.CopyInUse()!.Action, draft.CopyInUse()!.Value));
    }

    [Fact]
    public void WhileStopped_EditsAreUsedAtOnce()
    {
        var draft = DoubleOnLoss();

        draft.Shown.Value = 50;
        draft.Edited(betting: false);

        Assert.False(draft.Pending);
        Assert.Equal(50m, draft.CopyInUse()!.Value);
    }

    [Fact]
    public void ARuleAddedWhileBetting_IsNotUsedUntilApplied()
    {
        var draft = RuleDraft.Added(new ReactionRule { Value = 100 });

        draft.Edited(betting: true);
        Assert.Null(draft.CopyInUse());

        draft.Apply();
        Assert.NotNull(draft.CopyInUse());
    }

    [Fact]
    public void TurningARuleOff_WorksAtOnce_WithoutItsWaitingEdits()
    {
        var draft = DoubleOnLoss();
        draft.Shown.Value = 7;
        draft.Edited(betting: true);

        draft.SetEnabled(false);
        Assert.True(draft.Pending);
        Assert.Equal((false, 100m), (draft.CopyInUse()!.Enabled, draft.CopyInUse()!.Value));

        draft.SetEnabled(true);
        Assert.False(draft.Pending);
        Assert.Equal((true, 7m), (draft.CopyInUse()!.Enabled, draft.CopyInUse()!.Value));
    }

    [Theory]
    [InlineData(ReactionAction.DecreaseBetPercent, 100)]
    [InlineData(ReactionAction.IncreaseChancePercent, 100)]
    [InlineData(ReactionAction.SetBet, 0)]
    [InlineData(ReactionAction.SetChance, 0)]
    [InlineData(ReactionAction.Stop, 0)]
    public void ChangingTheAction_KeepsTheValueOnlyInTheSameUnit(ReactionAction action, int value)
    {
        var draft = DoubleOnLoss();

        draft.SetAction(action);

        Assert.Equal((action, (decimal)value), (draft.Shown.Action, draft.Shown.Value));
    }
}
