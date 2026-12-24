using System.Net;
using Gambler.Bot.Core.Helpers;
using Gambler.Bot.Core.Sites;
using Gambler.Bot.Core.Sites.Classes;

namespace Gambler.Bot.Sites.Tests;

/// <summary>Only a real Cloudflare challenge may be shown as a captcha; a refused login must simply fail.</summary>
public sealed class RefusedLoginReplayTests
{
    const string Challenge = "<html><title>Just a moment...</title><script>window._cf_chl_opt={}</script></html>";

    readonly ReplaySiteClient client = new();
    readonly List<string> captchas = new();
    readonly List<bool> finished = new();

    T Prepare<T>(T site) where T : BaseSite
    {
        site.SiteClientFactory = new ReplaySiteClientFactory(client);
        site.OnBrowserBypassRequired = _ => Task.FromResult(new BrowserConfig { Cookies = new CookieContainer(), Headers = new() });
        site.OnCFCaptchaBypass = html => { captchas.Add(html); return Task.CompletedTask; };
        site.LoginFinished += (_, e) => finished.Add(e.Success);
        return site;
    }

    static Task<bool> LogIn(DuckDice site) => site.LogIn("https://duckdice.io",
        new[] { new LoginParamValue { Param = site.LoginParams[0], Value = "wrong" } });

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    public async Task DuckDice_InvalidCredentials_FailsAtOnceWithoutACaptcha(HttpStatusCode status)
    {
        client.On(HttpMethod.Get, "bot/user-info", "Invalid credentials", status);

        Assert.False(await LogIn(Prepare(new DuckDice(null))));

        Assert.Empty(captchas);
        Assert.Single(client.Requests);
        Assert.Equal(new[] { false }, finished);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DuckDice_Challenge_IsShownAndTheLoginTriedAgain(bool byHeader)
    {
        string page = byHeader ? "<html></html>" : Challenge;
        client.On(HttpMethod.Get, "bot/user-info", _ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent(page) };
            if (byHeader)
                response.Headers.Add("cf-mitigated", "challenge");
            return response;
        });
        client.On(HttpMethod.Get, "bot/user-info", "Invalid credentials", HttpStatusCode.Unauthorized);

        Assert.False(await LogIn(Prepare(new DuckDice(null))));

        Assert.Equal(page, Assert.Single(captchas));
        Assert.Equal(2, client.Requests.Count);
        Assert.Equal(new[] { false }, finished);
    }

    [Fact]
    public async Task Stake_BrowserLoginRefused_FailsAtOnceWithoutACaptcha()
    {
        client.On(HttpMethod.Post, "_api/graphql", "Unauthorized", HttpStatusCode.Unauthorized);

        Assert.False(await Prepare(new Stake(null)).BrowserLogin("https://stake.com"));

        Assert.Empty(captchas);
        Assert.Single(client.Requests);
        Assert.Equal(new[] { false }, finished);
    }
}
