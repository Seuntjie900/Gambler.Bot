using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Engine.Executors;
using Gambler.Bot.Helpers;
using Gambler.Bot.Strategies.Helpers;
using static Gambler.Bot.Engine.Tests.Fixtures;

namespace Gambler.Bot.Engine.Tests;

public class ErrorPolicyTests
{
    static readonly BetFailure Balance = new(ErrorType.BalanceTooLow, "low");
    static readonly BetFailure Tip = new(ErrorType.Tip, "tip failed");

    [Fact]
    public void ConfiguredAction_Applies()
    {
        var policy = new ErrorPolicy(type => type == ErrorType.BalanceTooLow ? ErrorActions.Retry : null);
        Assert.Equal(ErrorActions.Retry, policy.Resolve(new StubStrategy(), Balance));
    }

    [Fact]
    public void StrategyHandlingTheError_Wins()
    {
        var strategy = new StubStrategy { HandleError = e => ErrorActions.Reset };
        var policy = new ErrorPolicy(type => ErrorActions.Stop);

        Assert.Equal(ErrorActions.Reset, policy.Resolve(strategy, Balance));
        Assert.Equal(ErrorType.BalanceTooLow, Assert.Single(strategy.ErrorsSeen));
    }

    [Fact]
    public void StrategyNotHandlingTheError_FallsBackToTheSetting()
    {
        var strategy = new StubStrategy { HandleError = e => null };
        Assert.Equal(ErrorActions.ResumeAsLoss, new ErrorPolicy(t => ErrorActions.ResumeAsLoss).Resolve(strategy, Balance));
        Assert.Single(strategy.ErrorsSeen);
    }

    [Fact]
    public void NothingConfigured_BettingErrorsStop_OthersAreIgnored()
    {
        var policy = new ErrorPolicy();
        Assert.Equal(ErrorActions.Stop, policy.Resolve(null, Balance));
        Assert.Equal(ErrorActions.Resume, policy.Resolve(null, Tip));
    }

    [Theory]
    [InlineData(ErrorType.BalanceTooLow, true)]
    [InlineData(ErrorType.BetMismatch, true)]
    [InlineData(ErrorType.InvalidBet, true)]
    [InlineData(ErrorType.BetTooLow, true)]
    [InlineData(ErrorType.NotImplemented, true)]
    [InlineData(ErrorType.Other, true)]
    [InlineData(ErrorType.Unknown, true)]
    [InlineData(ErrorType.Withdrawal, false)]
    [InlineData(ErrorType.Tip, false)]
    [InlineData(ErrorType.ResetSeed, false)]
    [InlineData(ErrorType.Bank, false)]
    public void BettingErrors(ErrorType type, bool betting) => Assert.Equal(betting, ErrorPolicy.IsBettingError(type));

    [Fact]
    public void SiteActionChoices_AreContinueResetStop()
        => Assert.Equal(new[] { ErrorActions.Resume, ErrorActions.Reset, ErrorActions.Stop }, ErrorPolicy.SiteActionChoices);

    [Theory]
    [InlineData(ErrorActions.Stop, ErrorActions.Stop)]
    [InlineData(ErrorActions.Reset, ErrorActions.Reset)]
    [InlineData(ErrorActions.Resume, ErrorActions.Resume)]
    [InlineData(ErrorActions.Retry, ErrorActions.Resume)]
    [InlineData(ErrorActions.ResumeAsWin, ErrorActions.Resume)]
    [InlineData(ErrorActions.ResumeAsLoss, ErrorActions.Resume)]
    public void AsSiteActionChoice(ErrorActions setting, ErrorActions expected)
        => Assert.Equal(expected, ErrorPolicy.AsSiteActionChoice(setting));

    [Theory]
    [InlineData(ErrorType.Withdrawal, ErrorActions.Stop, ErrorActions.Stop)]
    [InlineData(ErrorType.Tip, ErrorActions.Reset, ErrorActions.Reset)]
    [InlineData(ErrorType.Bank, ErrorActions.Resume, ErrorActions.Resume)]
    [InlineData(ErrorType.ResetSeed, ErrorActions.Retry, ErrorActions.Resume)]
    [InlineData(ErrorType.Withdrawal, ErrorActions.ResumeAsLoss, ErrorActions.Resume)]
    public void SiteActionError_UsesTheSetting(ErrorType type, ErrorActions setting, ErrorActions expected)
    {
        var policy = new ErrorPolicy(t => t == type ? setting : null);
        Assert.Equal(expected, policy.ResolveSiteActionError(new StubStrategy(), new BetFailure(type, "failed")));
    }

    [Fact]
    public void SiteActionError_NothingConfigured_Continues()
        => Assert.Equal(ErrorActions.Resume, new ErrorPolicy().ResolveSiteActionError(null, Tip));

    [Fact]
    public void SiteActionError_TheStrategyCanStopOrReset()
    {
        var policy = new ErrorPolicy(t => ErrorActions.Resume);
        Assert.Equal(ErrorActions.Stop, policy.ResolveSiteActionError(new StubStrategy { HandleError = e => ErrorActions.Stop }, Tip));
        Assert.Equal(ErrorActions.Reset, policy.ResolveSiteActionError(new StubStrategy { HandleError = e => ErrorActions.Reset }, Tip));
        Assert.Equal(ErrorActions.Resume, policy.ResolveSiteActionError(new StubStrategy { HandleError = e => ErrorActions.Retry }, Tip));
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(3, 0, true)]
    [InlineData(3, 2, true)]
    [InlineData(3, 3, false)]
    [InlineData(-1, 1000, true)]
    public void CanRetry(int maxRetries, int retriesSoFar, bool allowed)
        => Assert.Equal(allowed, new ErrorPolicy { MaxRetries = maxRetries }.CanRetry(retriesSoFar));
}

/// <summary>What the session does when a bet cannot be placed.</summary>
public class SessionFailureTests
{
    static (BettingSession session, FakeClock clock) Session(FakeExecutor executor, StubStrategy strategy, ErrorActions action,
        int maxRetries = 3, InternalBetSettings? settings = null)
    {
        var clock = new FakeClock();
        var context = new BettingContext(executor, strategy, settings ?? new InternalBetSettings(), new SessionStats(true), Games.Dice) { TrackBettingSpeed = false };
        var options = new BettingSessionOptions
        {
            Clock = clock,
            ErrorPolicy = new ErrorPolicy(t => action) { MaxRetries = maxRetries, RetryDelay = TimeSpan.FromSeconds(5) },
        };
        return (new BettingSession(context, options), clock);
    }

    [Fact]
    public async Task Retry_PlacesTheSameBetAgain_AfterTheRetryDelay()
    {
        var executor = new FakeExecutor(true, null, true);
        var strategy = new StubStrategy { Next = (b, w) => new PlaceDiceBet(3m, true, 49.5m) };
        var (session, clock) = Session(executor, strategy, ErrorActions.Retry);

        SessionResult result = await session.RunAsync(2);

        Assert.Equal(SessionEndReason.BetLimitReached, result.Reason);
        Assert.Equal(2, result.BetsPlaced);
        Assert.Equal(3, executor.Placed.Count);
        Assert.Same(executor.Placed[1], executor.Placed[2]);
        Assert.Equal(new[] { TimeSpan.FromSeconds(5) }, clock.Delays);
    }

    [Fact]
    public async Task Retry_GivesUpAfterTheLimit()
    {
        var executor = new FakeExecutor(null, null, null, null, true);
        var (session, clock) = Session(executor, new StubStrategy(), ErrorActions.Retry, maxRetries: 2);

        SessionResult result = await session.RunAsync(5);

        Assert.Equal(SessionEndReason.BetFailed, result.Reason);
        Assert.Contains("gave up after 2 retries", result.Message);
        Assert.Equal(3, executor.Placed.Count);
        Assert.Equal(0, result.BetsPlaced);
    }

    [Fact]
    public async Task Retry_NoRetriesAllowed_EndsAtTheFirstFailure()
    {
        var executor = new FakeExecutor(null, true);
        var (session, _) = Session(executor, new StubStrategy(), ErrorActions.Retry, maxRetries: 0);

        SessionResult result = await session.RunAsync(5);

        Assert.Equal(SessionEndReason.BetFailed, result.Reason);
        Assert.Single(executor.Placed);
    }

    [Fact]
    public async Task Retry_Unlimited()
    {
        var executor = new FakeExecutor(null, null, null, null, null, null, true);
        var (session, _) = Session(executor, new StubStrategy(), ErrorActions.Retry, maxRetries: -1);

        SessionResult result = await session.RunAsync(1);

        Assert.Equal(SessionEndReason.BetLimitReached, result.Reason);
        Assert.Equal(7, executor.Placed.Count);
    }

    [Fact]
    public async Task Retry_CountStartsAgain_AfterASuccessfulBet()
    {
        var executor = new FakeExecutor(null, null, true, null, null, true);
        var (session, _) = Session(executor, new StubStrategy(), ErrorActions.Retry, maxRetries: 2);

        SessionResult result = await session.RunAsync(2);

        Assert.Equal(SessionEndReason.BetLimitReached, result.Reason);
    }

    [Fact]
    public async Task Stop_EndsTheSession_WithTheError()
    {
        var executor = new FakeExecutor(true, null) { FailWith = new BetFailure(ErrorType.InvalidBet, "bad chance") };
        var (session, clock) = Session(executor, new StubStrategy(), ErrorActions.Stop);

        SessionResult result = await session.RunAsync(5);

        Assert.Equal(SessionEndReason.BetFailed, result.Reason);
        Assert.Equal("InvalidBet error: bad chance - set to stop.", result.Message);
        Assert.Equal(1, result.BetsPlaced);
        Assert.Empty(clock.Delays);
    }

    [Fact]
    public async Task Reset_PlacesTheStrategysResetBet()
    {
        var executor = new FakeExecutor(false, null, true);
        var strategy = new StubStrategy
        {
            Next = (b, w) => new PlaceDiceBet(8m, true, 49.5m),
            Reset = g => new PlaceDiceBet(1m, false, 20m),
        };
        var (session, _) = Session(executor, strategy, ErrorActions.Reset);

        await session.RunAsync(2);

        Assert.Equal(new[] { 1m, 8m, 1m }, executor.Placed.Select(b => b.Amount));
        Assert.Equal(2, strategy.ResetCalls);
    }

    [Theory]
    [InlineData(ErrorActions.ResumeAsWin, true)]
    [InlineData(ErrorActions.ResumeAsLoss, false)]
    public async Task ResumeAsWinOrLoss_AsksTheStrategyAsIfTheLastBetWonOrLost(ErrorActions action, bool expectedWin)
    {
        var executor = new FakeExecutor(false, null, true);
        var wins = new List<bool>();
        var strategy = new StubStrategy { Next = (b, w) => { wins.Add(w); return new PlaceDiceBet(2m, true, 49.5m); } };
        var (session, _) = Session(executor, strategy, action);

        await session.RunAsync(2);

        // the first call follows the real (lost) bet, the second follows the failure
        Assert.Equal(new[] { false, expectedWin }, wins.Take(2));
    }

    [Fact]
    public async Task ResumeAsWin_BeforeAnyBet_Resets()
    {
        var executor = new FakeExecutor(null, true);
        var strategy = new StubStrategy();
        var (session, _) = Session(executor, strategy, ErrorActions.ResumeAsWin);

        await session.RunAsync(1);

        Assert.Equal(2, strategy.ResetCalls);
        Assert.Equal(1, strategy.NextCalls); // only after the bet that went through
    }

    [Fact]
    public async Task BetsAfterAFailure_KeepTheBetLimits()
    {
        var executor = new FakeExecutor(false, null, true);
        var strategy = new StubStrategy { Reset = g => new PlaceDiceBet(50m, true, 49.5m), Next = (b, w) => new PlaceDiceBet(50m, true, 49.5m) };
        var (session, _) = Session(executor, strategy, ErrorActions.Reset, settings: new InternalBetSettings { EnableMaxBet = true, MaxBet = 5m });

        await session.RunAsync(2);

        Assert.All(executor.Placed, b => Assert.Equal(5m, b.Amount));
    }

    [Fact]
    public async Task BetFailedEvent_SaysWhatHappensNext()
    {
        var executor = new FakeExecutor(null, null, true) { FailWith = new BetFailure(ErrorType.BalanceTooLow, "low") };
        var (session, _) = Session(executor, new StubStrategy(), ErrorActions.Retry);
        var events = new List<BetFailedEventArgs>();
        session.BetFailed += (s, e) => events.Add(e);

        await session.RunAsync(1);

        Assert.Equal(new[] { 1, 2 }, events.Select(e => e.Retry));
        Assert.All(events, e => Assert.Equal(ErrorActions.Retry, e.Action));
        Assert.All(events, e => Assert.Equal(ErrorType.BalanceTooLow, e.Failure.Type));
    }

    [Fact]
    public async Task StopDuringTheRetryDelay_EndsWithoutRetrying()
    {
        var executor = new FakeExecutor(null, true);
        var (session, clock) = Session(executor, new StubStrategy(), ErrorActions.Retry);
        clock.OnDelay = d => session.RequestStop("user stop");

        SessionResult result = await session.RunAsync(5);

        Assert.Equal(SessionEndReason.Stopped, result.Reason);
        Assert.Equal("user stop", result.Message);
        Assert.Single(executor.Placed);
    }

    [Fact]
    public async Task StrategyHandlesTheError_ItsActionIsUsed()
    {
        var executor = new FakeExecutor(null, true);
        var strategy = new StubStrategy { HandleError = e => ErrorActions.Retry };
        var (session, _) = Session(executor, strategy, ErrorActions.Stop);

        SessionResult result = await session.RunAsync(1);

        Assert.Equal(SessionEndReason.BetLimitReached, result.Reason);
    }
}

/// <summary>Waiting between bets, stop and reset requests, and resuming.</summary>
public class SessionControlTests
{
    static (BettingSession session, FakeClock clock, FakeExecutor executor) Session(StubStrategy strategy, InternalBetSettings? settings = null,
        bool delays = true, params bool?[] outcomes)
    {
        var clock = new FakeClock();
        var executor = new FakeExecutor(outcomes);
        var context = new BettingContext(executor, strategy, settings ?? new InternalBetSettings(), new SessionStats(true), Games.Dice) { TrackBettingSpeed = false };
        var session = new BettingSession(context, new BettingSessionOptions { Clock = clock, ApplyBetDelays = delays });
        return (session, clock, executor);
    }

    [Fact]
    public async Task NoDelays_NoWaiting()
    {
        var (session, clock, _) = Session(new StubStrategy(), outcomes: new bool?[] { true, true, true });
        await session.RunAsync(3);
        Assert.Empty(clock.Delays);
    }

    [Fact]
    public async Task BetDelay_IsWaitedBeforeEachBet()
    {
        var strategy = new StubStrategy
        {
            Reset = g => new PlaceDiceBet(1m, true, 49.5m) { BetDelay = 250 },
            Next = (b, w) => new PlaceDiceBet(1m, true, 49.5m) { BetDelay = 250 },
        };
        var (session, clock, _) = Session(strategy, outcomes: new bool?[] { true, true });

        await session.RunAsync(2);

        Assert.Equal(new[] { TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(250) }, clock.Delays);
    }

    [Fact]
    public async Task BotSpeed_LimitsBetsPerSecond()
    {
        var settings = new InternalBetSettings { EnableBotSpeed = true, BotSpeed = 4 };
        var (session, clock, _) = Session(new StubStrategy(), settings, outcomes: new bool?[] { true, true, true });

        await session.RunAsync(3);

        Assert.All(clock.Delays, d => Assert.Equal(TimeSpan.FromMilliseconds(250), d));
        Assert.Equal(3, clock.Delays.Count);
    }

    [Fact]
    public async Task SiteTimeToBet_IsWaited()
    {
        var (session, clock, executor) = Session(new StubStrategy(), outcomes: new bool?[] { true });
        executor.SiteTimeToBet = 700;

        await session.RunAsync(1);

        Assert.Equal(TimeSpan.FromMilliseconds(700), Assert.Single(clock.Delays));
    }

    [Fact]
    public async Task DelaysAreSkipped_WhenTurnedOff()
    {
        var settings = new InternalBetSettings { EnableBotSpeed = true, BotSpeed = 1 };
        var (session, clock, _) = Session(new StubStrategy(), settings, delays: false, outcomes: new bool?[] { true, true });
        await session.RunAsync(2);
        Assert.Empty(clock.Delays);
    }

    [Fact]
    public async Task RequestStop_DuringABetDelay_StopsBeforeTheBet()
    {
        var settings = new InternalBetSettings { EnableBotSpeed = true, BotSpeed = 1 };
        var (session, clock, executor) = Session(new StubStrategy(), settings, outcomes: new bool?[] { true, true, true });
        clock.OnDelay = d => { if (executor.Placed.Count == 2) session.RequestStop("Stop button clicked"); };

        SessionResult result = await session.RunAsync(10);

        Assert.Equal(SessionEndReason.Stopped, result.Reason);
        Assert.Equal("Stop button clicked", result.Message);
        Assert.Equal(2, result.BetsPlaced);
    }

    [Fact]
    public async Task RequestStop_WhileABetIsPlaced_FinishesThatBetFirst()
    {
        var (session, _, executor) = Session(new StubStrategy(), delays: false, outcomes: new bool?[] { true, true, true });
        var completed = new List<long>();
        session.BetCompleted += (s, e) => completed.Add(e.BetNumber);
        executor.OnPlacing = bet => { if (executor.Placed.Count == 2) session.RequestStop("stop"); };

        SessionResult result = await session.RunAsync(10);

        Assert.Equal(2, result.BetsPlaced);
        Assert.Equal(new long[] { 1, 2 }, completed);
    }

    [Fact]
    public async Task RequestStop_BeforeRunning_PlacesNothing()
    {
        var (session, _, executor) = Session(new StubStrategy(), outcomes: new bool?[] { true });
        session.RequestStop("early");

        SessionResult result = await session.RunAsync(5);

        Assert.Equal(SessionEndReason.Stopped, result.Reason);
        Assert.Empty(executor.Placed);
    }

    [Fact]
    public async Task RequestStop_FirstReasonWins()
    {
        var (session, _, executor) = Session(new StubStrategy(), delays: false, outcomes: new bool?[] { true, true });
        executor.OnPlacing = bet => { session.RequestStop("first"); session.RequestStop("second"); };

        SessionResult result = await session.RunAsync(5);

        Assert.Equal("first", result.Message);
    }

    [Fact]
    public async Task RequestReset_NextBetIsTheResetBet()
    {
        var strategy = new StubStrategy
        {
            Reset = g => new PlaceDiceBet(1m, true, 49.5m),
            Next = (b, w) => new PlaceDiceBet(b.TotalAmount * 2, true, 49.5m),
        };
        var (session, _, executor) = Session(strategy, delays: false, outcomes: new bool?[] { false, false, false, false });
        session.BetPlaced += (s, e) => { if (e.BetNumber == 2) session.RequestReset(); };

        await session.RunAsync(4);

        Assert.Equal(new[] { 1m, 2m, 1m, 2m }, executor.Placed.Select(b => b.Amount));
    }

    [Fact]
    public async Task ResumeFrom_ContinuesTheStrategy_InsteadOfStarting()
    {
        var strategy = new StubStrategy { Next = (b, w) => new PlaceDiceBet(b.TotalAmount * 2, true, 49.5m) };
        var (session, _, executor) = Session(strategy, delays: false, outcomes: new bool?[] { false });

        await session.RunAsync(1, resumeFrom: DiceBet(false, amount: 4m));

        Assert.Equal(0, strategy.ResetCalls);
        Assert.Equal(8m, Assert.Single(executor.Placed).Amount);
    }

    [Fact]
    public async Task ResumeFrom_AppliesBetLimits()
    {
        var strategy = new StubStrategy { Next = (b, w) => new PlaceDiceBet(100m, true, 49.5m) };
        var (session, _, executor) = Session(strategy, new InternalBetSettings { EnableMaxBet = true, MaxBet = 3m }, delays: false, outcomes: new bool?[] { true });

        await session.RunAsync(1, resumeFrom: DiceBet(true));

        Assert.Equal(3m, Assert.Single(executor.Placed).Amount);
    }

    [Fact]
    public async Task Result_CarriesTheLastBet()
    {
        var (session, _, _) = Session(new StubStrategy(), delays: false, outcomes: new bool?[] { true, false });
        SessionResult result = await session.RunAsync(2);
        Assert.False(result.LastBet!.IsWin);
        Assert.Same(session.LastBet, result.LastBet);
    }

    [Fact]
    public async Task BetPlaced_IsRaisedBeforeTheBetIsProcessed()
    {
        var (session, _, _) = Session(new StubStrategy(), delays: false, outcomes: new bool?[] { true });
        long countedWhenPlaced = -1;
        session.BetPlaced += (s, e) => countedWhenPlaced = session.Context.Stats.Bets;

        await session.RunAsync(1);

        Assert.Equal(0, countedWhenPlaced);
        Assert.Equal(1, session.Context.Stats.Bets);
    }

    [Fact]
    public async Task ExternalCancellation_EndsAsCancelled()
    {
        using var cancel = new CancellationTokenSource();
        var settings = new InternalBetSettings { EnableBotSpeed = true, BotSpeed = 1 };
        var (session, clock, _) = Session(new StubStrategy(), settings, outcomes: new bool?[] { true, true });
        clock.OnDelay = d => cancel.Cancel();

        SessionResult result = await session.RunAsync(5, cancel.Token);

        Assert.Equal(SessionEndReason.Cancelled, result.Reason);
    }
}

public class LiveSiteExecutorTests
{
    [Fact]
    public async Task PlacesTheBet_WithANewGuid()
    {
        var site = new FakeSite();
        var executor = new LiveSiteExecutor(site);
        var bet = new PlaceDiceBet(1m, true, 49.5m);

        Bet? result = await executor.PlaceBetAsync(bet);

        Assert.NotNull(result);
        Assert.False(string.IsNullOrEmpty(bet.GUID));
        Assert.Equal(bet.GUID, result!.Guid);
        Assert.Null(executor.LastFailure);
    }

    [Fact]
    public async Task EveryBetGetsItsOwnGuid()
    {
        var executor = new LiveSiteExecutor(new FakeSite());
        var first = new PlaceDiceBet(1m, true, 49.5m);
        var second = new PlaceDiceBet(1m, true, 49.5m);
        await executor.PlaceBetAsync(first);
        await executor.PlaceBetAsync(second);
        Assert.NotEqual(first.GUID, second.GUID);
    }

    [Fact]
    public async Task ResultForAnotherBet_IsAMismatch()
    {
        var site = new FakeSite { Respond = (bet, s) => s.Result(bet, true, guid: "someone else's bet") };
        var executor = new LiveSiteExecutor(site);

        Assert.Null(await executor.PlaceBetAsync(new PlaceDiceBet(1m, true, 49.5m)));
        Assert.Equal(ErrorType.BetMismatch, executor.LastFailure!.Type);
    }

    [Fact]
    public async Task TheSameResultTwice_IsAMismatch()
    {
        DiceBet? first = null;
        var site = new FakeSite { Respond = (bet, s) => first ??= s.Result(bet, true) };
        var executor = new LiveSiteExecutor(site);

        Assert.NotNull(await executor.PlaceBetAsync(new PlaceDiceBet(1m, true, 49.5m)));
        Assert.Null(await executor.PlaceBetAsync(new PlaceDiceBet(1m, true, 49.5m)));
        Assert.Equal(ErrorType.BetMismatch, executor.LastFailure!.Type);
    }

    [Fact]
    public async Task SiteError_DuringTheBet_IsTheFailure()
    {
        var site = new FakeSite();
        site.Respond = (bet, s) => { s.RaiseError(ErrorType.BalanceTooLow, "Insufficient funds"); return null; };
        var executor = new LiveSiteExecutor(site);

        Assert.Null(await executor.PlaceBetAsync(new PlaceDiceBet(1m, true, 49.5m)));
        Assert.Equal(new BetFailure(ErrorType.BalanceTooLow, "Insufficient funds"), executor.LastFailure);
    }

    [Fact]
    public async Task BaseSiteValidation_IsTheFailure()
    {
        var site = new FakeSite();
        var executor = new LiveSiteExecutor(site);

        Assert.Null(await executor.PlaceBetAsync(new PlaceDiceBet(-1m, true, 49.5m)));
        Assert.Equal(ErrorType.BetTooLow, executor.LastFailure!.Type);
        Assert.Equal(0, site.BetsReceived);
    }

    [Fact]
    public async Task NonBettingErrors_DuringTheBet_AreNotTheFailure()
    {
        var site = new FakeSite();
        site.Respond = (bet, s) => { s.RaiseError(ErrorType.Withdrawal, "withdraw failed"); return null; };
        var executor = new LiveSiteExecutor(site);

        Assert.Null(await executor.PlaceBetAsync(new PlaceDiceBet(1m, true, 49.5m)));
        Assert.Equal(ErrorType.Unknown, executor.LastFailure!.Type);
    }

    [Fact]
    public async Task ErrorsAfterTheBet_AreNotCaptured()
    {
        var site = new FakeSite();
        var executor = new LiveSiteExecutor(site);
        await executor.PlaceBetAsync(new PlaceDiceBet(1m, true, 49.5m));

        site.RaiseError(ErrorType.BalanceTooLow, "later");
        site.Respond = (bet, s) => null;
        Assert.Null(await executor.PlaceBetAsync(new PlaceDiceBet(1m, true, 49.5m)));

        Assert.Equal(ErrorType.Unknown, executor.LastFailure!.Type);
    }

    [Fact]
    public async Task SuccessAfterAFailure_ClearsTheFailure()
    {
        var site = new FakeSite { Respond = (bet, s) => null };
        var executor = new LiveSiteExecutor(site);
        await executor.PlaceBetAsync(new PlaceDiceBet(1m, true, 49.5m));
        site.Respond = (bet, s) => s.Result(bet, true);

        await executor.PlaceBetAsync(new PlaceDiceBet(1m, true, 49.5m));

        Assert.Null(executor.LastFailure);
    }

    [Fact]
    public void TimeToBet_ComesFromTheSite()
        => Assert.Equal(1234m, new LiveSiteExecutor(new FakeSite { TimeToBetMs = 1234 }).TimeToBet(new PlaceDiceBet(1m, true, 49.5m)));

    [Fact]
    public void Busy_WhileASiteActionRuns_OrTheHostSaysSo()
    {
        var site = new FakeSite();
        bool hostBusy = false;
        var executor = new LiveSiteExecutor(site, () => hostBusy);

        Assert.False(executor.IsBusy);
        hostBusy = true;
        Assert.True(executor.IsBusy);
        hostBusy = false;
        site.ActiveActions.Add(Gambler.Bot.Common.Helpers.SiteAction.Withdraw);
        Assert.True(executor.IsBusy);
    }

    [Fact]
    public async Task FullSession_AgainstTheFakeSite()
    {
        var site = new FakeSite();
        int bets = 0;
        site.Respond = (bet, s) => s.Result(bet, win: ++bets % 2 == 0);
        var context = new BettingContext(new LiveSiteExecutor(site), new StubStrategy(), new InternalBetSettings(), new SessionStats(true), Games.Dice)
        {
            TrackBettingSpeed = false,
        };

        SessionResult result = await new BettingSession(context).RunAsync(6);

        Assert.Equal(SessionEndReason.BetLimitReached, result.Reason);
        Assert.Equal(6, context.Stats.Bets);
        Assert.Equal(3, context.Stats.Wins);
    }
}
