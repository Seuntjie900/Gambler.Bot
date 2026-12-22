using Gambler.Bot.Classes;

namespace Gambler.Bot.Tests;

// UiThread is static: these tests change it, so they must not run alongside each other
[Collection(nameof(UiThreadTests))]
public class UiThreadTests
{
    sealed class FakeDispatcher : IUiDispatcher
    {
        public bool OnUiThread { get; set; }
        public List<string> Calls { get; } = new();
        public List<Action> Posted { get; } = new();

        public bool CheckAccess() => OnUiThread;

        public void Post(Action action)
        {
            Calls.Add("post");
            Posted.Add(action);
        }

        public void Invoke(Action action)
        {
            Calls.Add("invoke");
            bool was = OnUiThread;
            OnUiThread = true;
            action();
            OnUiThread = was;
        }

        public void RunPosted()
        {
            OnUiThread = true;
            foreach (Action a in Posted.ToList())
                a();
            Posted.Clear();
        }
    }

    static FakeDispatcher Use(bool onUiThread, bool post)
    {
        var dispatcher = new FakeDispatcher { OnUiThread = onUiThread };
        UiThread.Configure(dispatcher, () => post);
        return dispatcher;
    }

    [Fact]
    public void OnTheUiThread_RedirectDoesNothing_AndTheCallerCarriesOn()
    {
        var dispatcher = Use(onUiThread: true, post: true);
        bool ran = false;

        Assert.False(UiThread.Redirect(() => ran = true));

        Assert.False(ran);
        Assert.Empty(dispatcher.Calls);
    }

    [Fact]
    public void OffTheUiThread_PostsWhenSetTo()
    {
        var dispatcher = Use(onUiThread: false, post: true);
        bool ran = false;

        Assert.True(UiThread.Redirect(() => ran = true));
        Assert.False(ran); // not yet: posted
        dispatcher.RunPosted();

        Assert.True(ran);
        Assert.Equal(new[] { "post" }, dispatcher.Calls);
    }

    [Fact]
    public void OffTheUiThread_InvokesWhenSetTo()
    {
        var dispatcher = Use(onUiThread: false, post: false);
        bool ran = false;

        Assert.True(UiThread.Redirect(() => ran = true));

        Assert.True(ran); // invoked: done before Redirect returned
        Assert.Equal(new[] { "invoke" }, dispatcher.Calls);
    }

    [Fact]
    public void ThePolicyIsReadEachTime()
    {
        bool post = true;
        var dispatcher = new FakeDispatcher();
        UiThread.Configure(dispatcher, () => post);

        UiThread.Redirect(() => { });
        post = false;
        UiThread.Redirect(() => { });

        Assert.Equal(new[] { "post", "invoke" }, dispatcher.Calls);
    }

    [Fact]
    public void RedirectPosted_AlwaysPosts()
    {
        var dispatcher = Use(onUiThread: false, post: false);

        Assert.True(UiThread.RedirectPosted(() => { }));

        Assert.Equal(new[] { "post" }, dispatcher.Calls);
    }

    [Fact]
    public void Run_OnTheUiThread_RunsAtOnce()
    {
        var dispatcher = Use(onUiThread: true, post: true);
        bool ran = false;

        UiThread.Run(() => ran = true);

        Assert.True(ran);
        Assert.Empty(dispatcher.Calls);
    }

    [Fact]
    public void Run_OffTheUiThread_RunsItOnTheUiThread()
    {
        var dispatcher = Use(onUiThread: false, post: true);
        bool ranOnUi = false;

        UiThread.Run(() => ranOnUi = dispatcher.OnUiThread);
        dispatcher.RunPosted();

        Assert.True(ranOnUi);
    }

    [Fact]
    public void TheRedirectPattern_RunsTheHandlerBodyOnceOnTheUiThread()
    {
        var dispatcher = Use(onUiThread: false, post: true);
        var bodyRuns = new List<bool>();

        void Handler(int bet)
        {
            if (UiThread.Redirect(() => Handler(bet)))
                return;
            bodyRuns.Add(dispatcher.OnUiThread);
        }

        Handler(1);
        dispatcher.RunPosted();

        Assert.Equal(new[] { true }, bodyRuns);
    }

    [Fact]
    public void Configure_RejectsNulls()
    {
        Assert.Throws<ArgumentNullException>(() => UiThread.Configure(null!, () => true));
        Assert.Throws<ArgumentNullException>(() => UiThread.Configure(new FakeDispatcher(), null!));
    }
}
