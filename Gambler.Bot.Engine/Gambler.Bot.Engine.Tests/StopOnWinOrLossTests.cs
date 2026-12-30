using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Helpers;
using Gambler.Bot.Strategies.Helpers;
using static Gambler.Bot.Engine.Tests.Fixtures;

namespace Gambler.Bot.Engine.Tests;

/// <summary>Stop on win and stop on loss, and taking them back.</summary>
public class StopOnWinOrLossTests
{
    static BettingSession Create(FakeExecutor executor) => new(
        new BettingContext(executor, new StubStrategy(), new InternalBetSettings(), new SessionStats(true), Games.Dice) { TrackBettingSpeed = false },
        new BettingSessionOptions { Clock = new FakeClock() });

    static Task<SessionResult> Finish(Task<SessionResult> run) => run.WaitAsync(TimeSpan.FromSeconds(10));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StopsAtTheFirstSuchBet(bool onWin)
    {
        var session = Create(new FakeExecutor(!onWin, !onWin, onWin, onWin));
        session.Context.StopOnWin = onWin;
        session.Context.StopOnLoss = !onWin;

        SessionResult result = await Finish(session.RunAsync());

        Assert.Equal(3, result.BetsPlaced);
        Assert.Equal(onWin ? BettingPipeline.StopOnWinReason : BettingPipeline.StopOnLossReason, result.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TakenBack_BettingCarriesOn(bool onWin)
    {
        var session = Create(new FakeExecutor(!onWin, onWin, onWin));
        session.Context.StopOnWin = onWin;
        session.Context.StopOnLoss = !onWin;
        session.BetPlaced += (s, e) =>
        {
            // cancelled while the bet that would have stopped it is being handled
            if (e.BetNumber == 2)
                session.Context.StopOnWin = session.Context.StopOnLoss = false;
        };

        SessionResult result = await Finish(session.RunAsync(3));

        Assert.Equal(SessionEndReason.BetLimitReached, result.Reason);
    }
}
