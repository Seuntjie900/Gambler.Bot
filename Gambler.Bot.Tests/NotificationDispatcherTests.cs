using Gambler.Bot.Interfaces;
using Gambler.Bot.Notifications;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;

namespace Gambler.Bot.Tests;

public class NotificationDispatcherTests
{
    sealed class FakeProvider(string name, Func<string, CancellationToken, Task>? send = null) : INotificationProvider
    {
        public string Name => name;
        public ConcurrentQueue<string> Sent { get; } = new();
        public async Task SendAsync(string title, string message, CancellationToken cancellationToken)
        {
            if (send != null)
                await send(message, cancellationToken);
            Sent.Enqueue(message);
        }
    }

    static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    DateTime now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    readonly ConcurrentQueue<NotificationFailure> failures = new();
    readonly ConcurrentQueue<TimeSpan> waits = new();

    NotificationDispatcher Create(TimeSpan? sendTimeout = null, params INotificationProvider[] providers)
    {
        var dispatcher = new NotificationDispatcher(failures.Enqueue, sendTimeout, () => now, wait => { waits.Enqueue(wait); return Task.CompletedTask; });
        dispatcher.SetProviders(providers);
        return dispatcher;
    }

    static bool Send(NotificationDispatcher dispatcher, string message, string about = "trigger", bool limited = false)
        => dispatcher.Send(about, limited, () => ("Title", message));

    [Fact]
    public async Task GoesToEveryProvider_InOrder()
    {
        FakeProvider a = new("a"), b = new("b");
        var dispatcher = Create(null, a, b);
        Send(dispatcher, "1");
        Send(dispatcher, "2");
        await dispatcher.CloseAsync(Limit);

        Assert.Equal(new[] { "1", "2" }, a.Sent);
        Assert.Equal(new[] { "1", "2" }, b.Sent);
        Assert.Empty(failures);
    }

    [Fact]
    public async Task ATriggerThatIsTrueOnEveryBet_IsHeldBack_AndTheNextOneSaysHowMany()
    {
        var provider = new FakeProvider("a");
        var dispatcher = Create(null, provider);
        int composed = 0;
        for (int bet = 0; bet < 1000; bet++)
            dispatcher.Send("trigger", true, () => { composed++; return ("Title", "true"); });
        Assert.Equal(1, composed);
        Assert.True(Send(dispatcher, "other", "another trigger", limited: true));

        now += dispatcher.MinInterval;
        Assert.True(Send(dispatcher, "later", limited: true));
        await dispatcher.CloseAsync(Limit);

        Assert.Equal(new[] { "true", "other", "later\n(+999 more since the last notification)" }, provider.Sent);
    }

    [Fact]
    public void ManyDifferentTriggers_ShareAnOverallLimit_ButImportantOnesAlwaysPass()
    {
        var dispatcher = Create(null, new FakeProvider("a"));
        Assert.Equal(NotificationDispatcher.MaxPerMinute, Enumerable.Range(0, 100).Count(i => Send(dispatcher, "m", "trigger " + i, limited: true)));
        Assert.True(Send(dispatcher, "stopped", "stopped"));
        Assert.True(Send(dispatcher, "stopped", "stopped"));
        now += TimeSpan.FromMinutes(1);
        Assert.True(Send(dispatcher, "m", "trigger 99", limited: true));
    }

    [Fact]
    public async Task AServiceThatNeverAnswers_HoldsUpNeitherBettingNorTheOthers()
    {
        var never = new TaskCompletionSource();
        FakeProvider dead = new("dead", (_, _) => never.Task), alive = new("alive"); // ignores the token as well
        var dispatcher = Create(null, dead, alive);

        var time = Stopwatch.StartNew();
        for (int bet = 0; bet < 10_000; bet++)
            Send(dispatcher, bet.ToString());
        Assert.True(time.Elapsed < TimeSpan.FromSeconds(2), $"sending took {time.Elapsed}");

        await dispatcher.CloseAsync(TimeSpan.FromMilliseconds(500));
        Assert.Empty(dead.Sent);
        Assert.Equal("9999", alive.Sent.Last()); // a full queue drops the oldest
    }

    [Fact]
    public async Task ASlowProviderBlockingItsThread_DoesNotBlockSend()
    {
        using var release = new ManualResetEventSlim();
        var dispatcher = Create(null, new FakeProvider("a", (_, _) => { release.Wait(Limit); return Task.CompletedTask; }));
        var time = Stopwatch.StartNew();
        Send(dispatcher, "1");
        Assert.True(time.Elapsed < TimeSpan.FromSeconds(2));
        release.Set();
        await dispatcher.CloseAsync(Limit);
    }

    [Fact]
    public async Task AProviderThatNeverAnswers_IsGivenUp_AndReportedOnceAsNew()
    {
        var never = new TaskCompletionSource();
        var dispatcher = Create(TimeSpan.FromMilliseconds(30), new FakeProvider("dead", (_, _) => never.Task));
        Send(dispatcher, "1");
        Send(dispatcher, "2");
        await dispatcher.CloseAsync(Limit);

        Assert.Equal(new[] { false, true }, failures.Select(f => f.Repeated));
        Assert.All(failures, f => Assert.Equal("dead did not answer in time.", f.Message));
    }

    [Fact]
    public async Task APassingProblem_IsTriedAgain_AfterTheTimeTheServiceAskedFor()
    {
        int calls = 0;
        var provider = new FakeProvider("a", (_, _) => ++calls == 1 ? throw new NotificationException("busy", true, TimeSpan.FromSeconds(42)) : Task.CompletedTask);
        var dispatcher = Create(null, provider);
        Send(dispatcher, "1");
        await dispatcher.CloseAsync(Limit);

        Assert.Equal(new[] { "1" }, provider.Sent);
        Assert.Equal(new[] { TimeSpan.FromSeconds(42) }, waits);
        Assert.Empty(failures);
    }

    [Fact]
    public async Task ADeadService_IsTriedThreeTimes_AndTheQueueCarriesOn()
    {
        var http = new FakeHttp { Answer = _ => throw new HttpRequestException(HttpRequestError.ConnectionError) };
        var dispatcher = Create(null, new WebhookNotificationProvider(http.Client(), "https://localhost/SECRET"));
        Send(dispatcher, "1");
        Send(dispatcher, "2");
        await dispatcher.CloseAsync(Limit);

        Assert.Equal(6, http.Requests.Count);
        Assert.Equal(2, failures.Count);
        Assert.DoesNotContain("SECRET", failures.First().Message);
    }

    [Fact]
    public async Task ARefusal_IsNotTriedAgain()
    {
        var http = FakeHttp.Answering(HttpStatusCode.Unauthorized);
        var dispatcher = Create(null, new WebhookNotificationProvider(http.Client(), "https://localhost/"));
        Send(dispatcher, "1");
        await dispatcher.CloseAsync(Limit);

        Assert.Single(http.Requests);
        Assert.Contains("401", Assert.Single(failures).Message);
    }

    [Fact]
    public void AMessageThatCannotBeMade_DoesNotThrow()
    {
        var dispatcher = Create(null, new FakeProvider("a"));
        Assert.False(dispatcher.Send("trigger", true, () => throw new InvalidOperationException("Invalid Target Value")));
        Assert.Equal("Invalid Target Value", Assert.Single(failures).Message);
    }

    [Fact]
    public async Task ChangingTheSettings_StillSendsWhatWasQueued()
    {
        FakeProvider before = new("before"), after = new("after");
        var dispatcher = Create(null, before);
        Send(dispatcher, "1");
        dispatcher.SetProviders(new[] { after });
        Send(dispatcher, "2");
        await dispatcher.CloseAsync(Limit);
        SpinWait.SpinUntil(() => before.Sent.Count == 1, Limit);

        Assert.Equal(new[] { "1" }, before.Sent);
        Assert.Equal(new[] { "2" }, after.Sent);
        Assert.False(Send(dispatcher, "3")); // closed
    }
}
