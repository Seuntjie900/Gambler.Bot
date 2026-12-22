using Microsoft.Extensions.Logging;

namespace Gambler.Bot.Core.Tests.Code;

/// <summary>
/// Keeps every site logged in for the whole run. xunit runs one test method at a time for all sites, so
/// each site is logged in to once, one after the other, before any betting starts.
/// </summary>
public sealed class LiveSiteFixture : IAsyncLifetime
{
    readonly ILoggerFactory _logging = LoggerFactory.Create(builder => builder.AddConsole().SetMinimumLevel(LogLevel.Debug));
    readonly Dictionary<string, LiveBrowser> _browsers = new();
    readonly Dictionary<string, Task<LiveSite>> _loggedIn = new();

    /// <summary>A logged out instance of the site, for testing the login itself. The caller disposes it.</summary>
    public async Task<LiveSite> Open(string siteName)
    {
        var logger = _logging.CreateLogger(siteName);
        if (!_browsers.TryGetValue(siteName, out var browser) && SiteCatalog.Create(siteName, logger).NeedsBrowserBypass)
            _browsers[siteName] = browser = await LiveBrowser.OpenAsync(siteName, logger);
        return new LiveSite(siteName, browser, logger);
    }

    /// <summary>
    /// The site logged in with its main account. Only one attempt is made per site: if it fails, every
    /// test that needs it fails with the same error, without hammering the site's login.
    /// </summary>
    public Task<LiveSite> LoggedIn(string siteName)
    {
        if (!_loggedIn.TryGetValue(siteName, out var login))
            _loggedIn[siteName] = login = LogIn(siteName);
        return login;
    }

    async Task<LiveSite> LogIn(string siteName)
    {
        var live = await Open(siteName);
        try
        {
            bool success = live.Site.SupportsNormalLogin
                ? await live.LogIn(LiveAccounts.MainAccount(live.Site))
                : await live.BrowserLogIn();
            Assert.True(success && live.Site.LoggedIn, $"Could not log in to {siteName}. {live.DescribeErrors()}");
            return live;
        }
        catch
        {
            live.Dispose();
            throw;
        }
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var login in _loggedIn.Values.Where(login => login.IsCompletedSuccessfully))
            login.Result.Dispose();
        foreach (var browser in _browsers.Values)
            await browser.DisposeAsync();
        _logging.Dispose();
    }
}
