using System.Net;

namespace Gambler.Bot.Sites.Tests;

public class ReplaySiteClientTests
{
    [Fact]
    public async Task Unmatched_Is404_AndListed()
    {
        var client = new ReplaySiteClient();

        var response = await client.GetAsync("nothing/here");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("nothing/here", Assert.Single(client.Unexpected).Path);
    }

    [Fact]
    public async Task SeveralResponses_ComeInTurn_ThenTheLastRepeats()
    {
        var client = new ReplaySiteClient().On(HttpMethod.Get, "a", "1").On(HttpMethod.Get, "a", "2");

        Assert.Equal("1", await client.GetStringAsync("a"));
        Assert.Equal("2", await client.GetStringAsync("a"));
        Assert.Equal("2", await client.GetStringAsync("a"));
    }

    [Fact]
    public async Task Matching_IgnoresTheQuery_TheBaseAddress_AndSlashes()
    {
        var client = new ReplaySiteClient { BaseAddress = new Uri("https://site.test/api/") }.On(HttpMethod.Get, "/user/", "ok");

        Assert.Equal("ok", await client.GetStringAsync("https://site.test/api/user?x=1"));
        Assert.Equal("ok", await client.GetStringAsync("user"));
        Assert.Empty(client.Unexpected);
    }

    [Fact]
    public async Task MethodsAreMatchedSeparately()
    {
        var client = new ReplaySiteClient().On(HttpMethod.Post, "a", "posted");

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("a")).StatusCode);
        Assert.Equal("posted", await (await client.PostAsync("a", new StringContent("body"))).Content.ReadAsStringAsync());
        Assert.Equal("body", client.SentTo("a").Single(r => r.Method == HttpMethod.Post).Body);
    }

    [Fact]
    public async Task GetString_OnAnError_Throws_LikeHttpClient()
    {
        var client = new ReplaySiteClient().On(HttpMethod.Get, "a", "{}", HttpStatusCode.Unauthorized);

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetStringAsync("a"));
    }

    [Fact]
    public async Task Requests_CarryTheDefaultHeaders()
    {
        var client = new ReplaySiteClient().On(HttpMethod.Get, "a", "{}");
        client.DefaultHeaders["authorization"] = "Bearer k";

        await client.GetAsync("a");

        Assert.Equal("Bearer k", client.Requests.Single().Headers["Authorization"]);
    }

    [Fact]
    public async Task AfterDispose_RequestsFail()
    {
        var client = new ReplaySiteClient();
        client.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => client.GetAsync("a"));
    }
}
