using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Core.Sites;
using Gambler.Bot.Core.Sites.Classes;
using Microsoft.Extensions.Logging;
using ErrorEventArgs = Gambler.Bot.Common.Events.ErrorEventArgs;

namespace Gambler.Bot.Core.Tests.Code;

/// <summary>One site under test, with the errors it reported.</summary>
public sealed class LiveSite : IDisposable
{
    // long enough to log in by hand, including an emailed code
    static readonly TimeSpan BrowserLoginTimeout = TimeSpan.FromMinutes(10);
    static readonly TimeSpan LoginTimeout = TimeSpan.FromMinutes(3);
    // a multiplayer crash round can take minutes to finish
    static readonly TimeSpan CrashTimeout = TimeSpan.FromMinutes(5);
    static readonly TimeSpan ActionTimeout = TimeSpan.FromSeconds(60);
    static readonly TimeSpan CodeTimeout = TimeSpan.FromMinutes(5);

    readonly List<ErrorEventArgs> _errors = new();
    readonly RecordingLogger _log;
    LoginParamValue[] _secrets = Array.Empty<LoginParamValue>();

    public BaseSite Site { get; }
    public SiteLogins Settings { get; }

    /// <summary>The errors since the last action started.</summary>
    public ErrorEventArgs[] Errors { get { lock (_errors) return _errors.ToArray(); } }

    public decimal Balance => Site.Stats.Balance;
    public decimal BetAmount => Settings.betAmount ?? 0.000001m;

    public LiveSite(string siteName, LiveBrowser? browser, ILogger logger)
    {
        _log = new RecordingLogger(logger);
        Site = SiteCatalog.Create(siteName, _log);
        Settings = LiveAccounts.Settings(Site);
        Site.Error += (_, e) => { lock (_errors) _errors.Add(e); };
        // BaseSite only records that it is logged in when something listens to this
        Site.LoginFinished += (_, _) => { };
        if (browser != null)
            browser.Attach(Site);
        else
            Site.OnBrowserBypassRequired = _ => throw new InvalidOperationException(
                $"{siteName} asked for the browser bypass: set {nameof(BaseSite.NeedsBrowserBypass)} in its constructor so it is tested through the browser.");
        if (Settings.currency != null)
            Site.CurrentCurrency = Site.Currencies.FirstOrDefault(currency => currency.Equals(Settings.currency, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"{siteName} does not have the currency \"{Settings.currency}\".");
    }

    public Task<bool> LogIn(LoginParamValue[] details)
    {
        _secrets = details;
        return Run(() => Site.LogIn(Site.Mirrors[0], details), LoginTimeout, "log in");
    }

    public Task<bool> BrowserLogIn() => Run(() => Site.BrowserLogin(Site.Mirrors[0]), BrowserLoginTimeout, "log in through the browser");

    public Task<Bet?> PlaceBet(PlaceBet bet) =>
        Run(() => Site.PlaceBet(bet)!, bet.Game == Games.Crash ? CrashTimeout : ActionTimeout, $"place a {bet.Game} bet")!;

    /// <summary>Runs a site action, keeping only the errors it raises and giving up if it hangs.</summary>
    public Task<T> Run<T>(Func<Task<T>> action, string what) => Run(action, ActionTimeout, what);

    /// <summary>Runs an action the site may want a 2FA or emailed code for, leaving time to type it.</summary>
    public Task<T> RunWithCode<T>(Func<Task<T>> action, string what) => Run(action, CodeTimeout, what);

    async Task<T> Run<T>(Func<Task<T>> action, TimeSpan timeout, string what)
    {
        lock (_errors)
            _errors.Clear();
        _log.Clear();
        try
        {
            return await action().WaitAsync(timeout);
        }
        catch (TimeoutException)
        {
            throw new TimeoutException($"{Site.SiteName} took more than {timeout.TotalSeconds:0}s to {what}. {DescribeErrors()}");
        }
    }

    public void AssertNoErrors() => Assert.True(Errors.Length == 0, DescribeErrors());

    /// <summary>Asserts that a bet was refused, for one of the given reasons, and cost nothing.</summary>
    public void AssertRefused(Bet? bet, decimal balanceBefore, params ErrorType[] reasons)
    {
        Assert.True(bet == null, "The bet should have been refused, but was placed.");
        Assert.True(Errors.Any(error => reasons.Contains(error.Type)), $"Expected an error of type {string.Join(" or ", reasons)}. {DescribeErrors()}");
        Assert.Equal(balanceBefore, Balance, 8);
    }

    /// <summary>The errors since the last action started, and what the site class logged, without the login details.</summary>
    public string DescribeErrors()
    {
        string text = Errors.Length == 0
            ? "The site reported no errors."
            : "The site reported: " + string.Join("; ", Errors.Select(error => $"{error.Type}: {error.Message}"));
        if (_log.Warnings is { Length: > 0 } warnings)
            text += Environment.NewLine + "It logged: " + string.Join(Environment.NewLine, warnings);
        foreach (var secret in _secrets.Where(secret => secret.Value?.Length > 3))
            text = text.Replace(secret.Value, "***");
        return text;
    }

    public void Dispose()
    {
        Site.Disconnect();
        Site.OnBrowserBypassRequired = null;
        Site.OnCFCaptchaBypass = null;
        Site.OnCodeRequired = null;
    }
}
