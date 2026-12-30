using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Gambler.Bot.ScriptLibrary;

namespace Gambler.Bot.Tests;

public class ScriptLibraryClientTests
{
    // the examples of docs/bot-api.md of the website
    const string ListAnswer = """
        { "items": [ { "id": "0b0d2a53-4ba5-4d0b-a3b1-0d4c1a6b8a11", "name": "Careful martingale", "descriptionPreview": "Doubles after a loss.",
          "author": "alice", "language": "Lua", "game": "Dice", "site": null, "upvotes": 12, "downvotes": 1, "createdAtUtc": "2026-11-02T08:15:00Z", "somethingNew": 1,
          "newestVersion": { "id": "7f7c0f0e-6a4e-4a36-9a55-2f3c7a5c9d22", "revision": 3, "createdAtUtc": "2026-12-01T19:40:00.123Z" } } ],
          "page": 1, "pageSize": 20, "pageCount": 1, "totalCount": 1 }
        """;
    const string ScriptAnswer = """
        { "id": "0b0d2a53-4ba5-4d0b-a3b1-0d4c1a6b8a11", "name": "Careful martingale", "description": "Doubles after a loss.", "author": "alice", "language": "Lua",
          "game": "Dice", "site": null, "upvotes": 12, "downvotes": 1, "createdAtUtc": "2026-11-02T08:15:00Z", "isMine": false, "isDisabled": false, "myVote": "None",
          "newestVersion": { "id": "7f7c0f0e-6a4e-4a36-9a55-2f3c7a5c9d22", "revision": 3, "createdAtUtc": "2026-12-01T19:40:00Z" },
          "version": { "id": "7f7c0f0e-6a4e-4a36-9a55-2f3c7a5c9d22", "revision": 3, "createdAtUtc": "2026-12-01T19:40:00Z", "reviewStatus": "Approved" },
          "body": "-- é\r\nchance = 49.5\n", "versions": [], "url": "https://gambler.bot/Scripts?id=0b0d2a53-4ba5-4d0b-a3b1-0d4c1a6b8a11" }
        """;
    static readonly Guid Id = Guid.Parse("0b0d2a53-4ba5-4d0b-a3b1-0d4c1a6b8a11");

    sealed class Website(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return answer(request, cancellationToken);
        }
    }

    static HttpResponseMessage Answer(string body, HttpStatusCode status = HttpStatusCode.OK, string type = "application/json")
        => new(status) { Content = new StringContent(body, Encoding.UTF8, type) };

    static (ScriptLibraryClient, Website) Create(Func<HttpResponseMessage> answer)
    {
        var website = new Website((_, _) => Task.FromResult(answer()));
        return (new ScriptLibraryClient(new HttpClient(website) { BaseAddress = ScriptLibraryClient.Website }, "Gambler.Bot/5.2.0"), website);
    }

    [Fact]
    public async Task List_SendsTheFilters_WithAUserAgent_AndNoSignIn()
    {
        var (client, website) = Create(() => Answer(ListAnswer));
        LibraryPage page = await client.ListAsync(new LibraryQuery(" a&b=c ", "Lua", "Range Dice", null, "newest", 2, 20));

        HttpRequestMessage request = Assert.Single(website.Requests);
        Assert.Equal("https://gambler.bot/api/v1/scripts?sort=newest&page=2&pageSize=20&search=a%26b%3Dc&language=Lua&game=Range%20Dice", request.RequestUri!.AbsoluteUri);
        Assert.Equal("Gambler.Bot/5.2.0", request.Headers.UserAgent.ToString());
        Assert.Null(request.Headers.Authorization);

        LibraryListItem item = Assert.Single(page.Items);
        Assert.Equal((Id, "Careful martingale", "alice", "Lua", "Dice", (string?)null, 12, 1), (item.Id, item.Name, item.Author, item.Language, item.Game, item.Site, item.Upvotes, item.Downvotes));
        Assert.Equal(3, item.NewestVersion!.Revision);
    }

    [Fact]
    public async Task Get_GivesTheCodeUnchanged()
    {
        var (client, website) = Create(() => Answer(ScriptAnswer));
        LibraryScript script = await client.GetAsync(Id);
        Assert.Equal("-- é\r\nchance = 49.5\n", script.Body);
        Assert.Equal(3, script.Version.Revision);
        Assert.EndsWith("/api/v1/scripts/" + Id, website.Requests[0].RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task Names_AreRead()
    {
        var (client, website) = Create(() => Answer("""["Lua","Python"]"""));
        Assert.Equal(new[] { "Lua", "Python" }, await client.LanguagesAsync());
        await client.GamesAsync();
        await client.SitesAsync();
        Assert.Equal(new[] { "/api/v1/scripts/languages", "/api/v1/scripts/games", "/api/v1/scripts/sites" }, website.Requests.Select(r => r.RequestUri!.AbsolutePath));
    }

    [Theory]
    [InlineData(404, "text/html", "not available")] // the website without the library
    [InlineData(404, "application/problem+json", "no longer")]
    [InlineData(400, "application/problem+json", "filter")]
    [InlineData(403, "text/plain", "not available")]
    [InlineData(302, "text/html", "not available")]
    [InlineData(500, "text/html", "not available")]
    [InlineData(200, "text/html", "does not understand")]
    public async Task OtherAnswers_BecomeAMessageForTheUser(int status, string type, string expected)
    {
        var (client, _) = Create(() => Answer("{}", (HttpStatusCode)status, type));
        var error = await Assert.ThrowsAsync<ScriptLibraryException>(() => client.GetAsync(Id));
        Assert.Contains(expected, error.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("[]")]
    public async Task DamagedAnswers_BecomeAMessage(string body)
    {
        var (client, _) = Create(() => Answer(body));
        await Assert.ThrowsAsync<ScriptLibraryException>(() => client.GetAsync(Id));
        await Assert.ThrowsAsync<ScriptLibraryException>(() => client.ListAsync(new LibraryQuery()));
    }

    [Fact]
    public async Task AnotherScriptThanAskedFor_IsRefused()
    {
        var (client, _) = Create(() => Answer(ScriptAnswer));
        await Assert.ThrowsAsync<ScriptLibraryException>(() => client.GetAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task TooManyRequests_SaysHowLongToWait()
    {
        var (client, _) = Create(() =>
        {
            HttpResponseMessage answer = Answer("{}", HttpStatusCode.TooManyRequests);
            answer.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(42));
            return answer;
        });
        Assert.Contains("42 seconds", (await Assert.ThrowsAsync<ScriptLibraryException>(() => client.LanguagesAsync())).Message);
    }

    [Fact]
    public async Task NoConnection_AndNoAnswer_BecomeAMessage_ButCancellingDoesNot()
    {
        ScriptLibraryClient Failing(Func<CancellationToken, Task<HttpResponseMessage>> answer, TimeSpan timeout)
            => new(new HttpClient(new Website((_, c) => answer(c))) { BaseAddress = ScriptLibraryClient.Website, Timeout = timeout }, "Gambler.Bot/5.2.0");
        static async Task<HttpResponseMessage> Never(CancellationToken c) { await Task.Delay(Timeout.Infinite, c); return null!; }

        Assert.Contains("reached", (await Assert.ThrowsAsync<ScriptLibraryException>(() => Failing(_ => throw new HttpRequestException("x"), TimeSpan.FromSeconds(5)).LanguagesAsync())).Message);
        Assert.Contains("in time", (await Assert.ThrowsAsync<ScriptLibraryException>(() => Failing(Never, TimeSpan.FromMilliseconds(50)).LanguagesAsync())).Message);
        using var cancel = new CancellationTokenSource(50);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Failing(Never, TimeSpan.FromSeconds(30)).LanguagesAsync(cancel.Token));
    }

    [Theory]
    [InlineData("https://gambler.bot/Scripts?id=1", true)]
    [InlineData("http://gambler.bot/Scripts", false)]
    [InlineData("https://gambler.bot.example.com/", false)]
    [InlineData("https://gambler.bot@example.com/", false)]
    [InlineData("file:///C:/Windows/System32/calc.exe", false)]
    [InlineData(null, false)]
    public void OnlyPagesOfTheWebsite_AreOpened(string? address, bool allowed)
        => Assert.Equal(allowed, ScriptLibraryClient.WebsitePage(address) != null);
}
