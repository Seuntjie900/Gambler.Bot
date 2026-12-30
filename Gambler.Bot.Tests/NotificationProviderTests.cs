using Gambler.Bot.Interfaces;
using Gambler.Bot.Notifications;
using Gambler.Bot.Strategies.Helpers;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Gambler.Bot.Tests;

/// <summary>Answers requests without a network, and keeps what was sent.</summary>
sealed class FakeHttp : HttpMessageHandler
{
    public List<(Uri Address, string Body, AuthenticationHeaderValue? Authorization)> Requests { get; } = new();
    public Func<CancellationToken, Task<HttpResponseMessage>> Answer { get; set; } = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));

    public static FakeHttp Answering(HttpStatusCode status, string body = "", TimeSpan? retryAfter = null) => new()
    {
        Answer = _ =>
        {
            var response = new HttpResponseMessage(status) { Content = new StringContent(body) };
            if (retryAfter != null)
                response.Headers.RetryAfter = new RetryConditionHeaderValue(retryAfter.Value);
            return Task.FromResult(response);
        }
    };

    public HttpClient Client(TimeSpan? timeout = null) => new(this) { Timeout = timeout ?? TimeSpan.FromSeconds(10) };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string body = await request.Content!.ReadAsStringAsync(cancellationToken);
        lock (Requests)
            Requests.Add((request.RequestUri!, body, request.Headers.Authorization));
        return await Answer(cancellationToken);
    }
}

public class NotificationProviderTests
{
    const string DiscordAddress = "https://discord.com/api/webhooks/1/SECRET", TelegramToken = "123:SECRET";
    readonly FakeHttp http = new();

    async Task<JsonElement> Sent(INotificationProvider provider, string title = "Title", string message = "Message")
    {
        await provider.SendAsync(title, message, CancellationToken.None);
        return JsonDocument.Parse(Assert.Single(http.Requests).Body).RootElement;
    }

    [Fact]
    public async Task Webhook_PostsTitleAndMessage()
    {
        JsonElement body = await Sent(new WebhookNotificationProvider(http.Client(), " http://localhost:1/hook "));
        Assert.Equal("Title", body.GetProperty("title").GetString());
        Assert.Equal("Message", body.GetProperty("message").GetString());
        Assert.Equal("http://localhost:1/hook", http.Requests[0].Address.ToString());
    }

    [Fact]
    public async Task Discord_CannotMentionAnyone_AndIsCutToItsLimit()
    {
        JsonElement body = await Sent(new DiscordNotificationProvider(http.Client(), DiscordAddress), message: "@everyone " + new string('x', 3000));
        Assert.Equal(0, body.GetProperty("allowed_mentions").GetProperty("parse").GetArrayLength());
        Assert.Equal(2000, body.GetProperty("content").GetString()!.Length);
        Assert.StartsWith("**Title**\n@everyone", body.GetProperty("content").GetString());
    }

    [Fact]
    public async Task Telegram_SendsToTheChat()
    {
        JsonElement body = await Sent(new TelegramNotificationProvider(http.Client(), TelegramToken, "-100"));
        Assert.Equal("https://api.telegram.org/bot123:SECRET/sendMessage", http.Requests[0].Address.ToString());
        Assert.Equal("-100", body.GetProperty("chat_id").GetString());
        Assert.Equal("Title\nMessage", body.GetProperty("text").GetString());
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("tk_1", "Bearer tk_1")]
    public async Task Ntfy_SendsToTheTopic_WithATokenIfThereIsOne(string token, string? authorization)
    {
        JsonElement body = await Sent(new NtfyNotificationProvider(http.Client(), "", "my-topic", token));
        Assert.Equal("https://ntfy.sh/", http.Requests[0].Address.ToString());
        Assert.Equal("my-topic", body.GetProperty("topic").GetString());
        Assert.Equal(authorization, http.Requests[0].Authorization?.ToString());
    }

    [Theory]
    [InlineData("Webhook", "Address", "SECRET")]
    [InlineData("Webhook", "Address", "file:///SECRET")]
    [InlineData("Discord", "Address", "https://example.com/api/webhooks/SECRET")]
    [InlineData("Discord", "Address", "http://discord.com/api/webhooks/SECRET")]
    [InlineData("Telegram", "Token", "SECRET/../x")]
    [InlineData("Ntfy", "Topic", "SECRET topic")]
    public void WrongDetails_AreRefused_WithoutRepeatingThem(string id, string key, string value)
    {
        NotificationServiceType type = NotificationServices.All.Single(t => t.Id == id);
        var values = type.Fields.ToDictionary(f => f.Key, f => f.Key == "Chat" ? "1" : f.Default);
        values[key] = value;
        Assert.DoesNotContain("SECRET", Assert.Throws<ArgumentException>(() => type.Create(values, http.Client())).ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, false)]
    [InlineData(HttpStatusCode.Redirect, false)]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.BadGateway, true)]
    public async Task ARefusal_SaysWhy_AndWhetherToRetry(HttpStatusCode status, bool canRetry)
    {
        var provider = new DiscordNotificationProvider(FakeHttp.Answering(status, "SECRET", TimeSpan.FromSeconds(7)).Client(), DiscordAddress);
        var e = await Assert.ThrowsAsync<NotificationException>(() => provider.SendAsync("t", "m", CancellationToken.None));
        Assert.Contains(((int)status).ToString(), e.Message);
        Assert.Equal(canRetry, e.CanRetry);
        Assert.Equal(TimeSpan.FromSeconds(7), e.RetryAfter);
        Assert.DoesNotContain("SECRET", e.ToString());
    }

    [Fact]
    public async Task Telegram_ShowsItsExplanation()
    {
        var client = FakeHttp.Answering(HttpStatusCode.BadRequest, """{"ok":false,"description":"Bad Request: chat not found"}""").Client();
        var e = await Assert.ThrowsAsync<NotificationException>(() => new TelegramNotificationProvider(client, TelegramToken, "1").SendAsync("t", "m", CancellationToken.None));
        Assert.Contains("chat not found", e.Message);
    }

    [Fact]
    public async Task ADeadService_IsReported_WithoutTheAddress()
    {
        http.Answer = _ => throw new HttpRequestException(HttpRequestError.ConnectionError, "refused " + TelegramToken);
        var e = await Assert.ThrowsAsync<NotificationException>(() => new TelegramNotificationProvider(http.Client(), TelegramToken, "1").SendAsync("t", "m", CancellationToken.None));
        Assert.True(e.CanRetry);
        Assert.DoesNotContain("SECRET", e.ToString());
    }

    [Fact]
    public async Task ASlowService_TimesOut()
    {
        http.Answer = async token => { await Task.Delay(Timeout.Infinite, token); return new HttpResponseMessage(); };
        var provider = new WebhookNotificationProvider(http.Client(TimeSpan.FromMilliseconds(50)), "https://localhost/");
        var e = await Assert.ThrowsAsync<NotificationException>(() => provider.SendAsync("t", "m", CancellationToken.None));
        Assert.Equal("Webhook did not answer in time.", e.Message);
    }

    [Fact]
    public void Notify_IsTheLastTriggerAction_SoSavedNumbersKeepTheirMeaning()
    {
        Assert.Equal(12, (int)TriggerAction.Notify);
        Assert.Equal(TriggerAction.Notify, Enum.GetValues<TriggerAction>().Max());
        Assert.Equal(11, (int)TriggerAction.Switch);
    }
}

public class NotificationSettingsTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("gambler-bot-test").FullName;
    public void Dispose() => Directory.Delete(folder, true);

    ISecretProtector KeyFile(string name = "a.key") => new KeyFileSecretProtector(Path.Combine(folder, name));

    [Fact]
    public void Secrets_AreEncryptedInTheFile_AndReadBack()
    {
        foreach (ISecretProtector protector in new[] { KeyFile(), SecretProtector.Create(folder) })
        {
            NotificationServiceType type = NotificationServices.All.Single(t => t.Id == "Telegram");
            var saved = NotificationServices.Write(type, true, new Dictionary<string, string> { ["Token"] = "123:SÉCRET", ["Chat"] = "42" }, protector);
            string json = JsonSerializer.Serialize(saved);
            Assert.DoesNotContain("123:", json);
            Assert.DoesNotContain("CRET", json);
            Assert.Contains("42", json);

            var values = NotificationServices.Read(type, JsonSerializer.Deserialize<NotificationServiceSettings>(json), protector, out bool unreadable);
            Assert.False(unreadable);
            Assert.Equal("123:SÉCRET", values["Token"]);
        }
    }

    [Fact]
    public void Secrets_AreNotEncryptedTheSameWayTwice()
    {
        ISecretProtector protector = KeyFile();
        Assert.NotEqual(protector.Protect("a"), protector.Protect("a"));
    }

    [Theory]
    [InlineData("plain text")]
    [InlineData("aes:not base64!")]
    [InlineData("aes:AAAA")]
    [InlineData("dpapi:AAAA")]
    public void Nonsense_CannotBeRead_ButDoesNotThrow(string stored)
    {
        ISecretProtector protector = KeyFile();
        protector.Protect("a");
        Assert.Null(protector.Unprotect(stored));
        Assert.Null(SecretProtector.Create(folder).Unprotect(stored));
    }

    [Fact]
    public void OnlyUsableEnabledServicesAreUsed_AndTheOthersReported()
    {
        ISecretProtector here = KeyFile(), elsewhere = KeyFile("b.key");
        here.Protect("x");
        NotificationServiceSettings Webhook(string address, bool enabled, ISecretProtector protector)
            => NotificationServices.Write(NotificationServices.All[0], enabled, new Dictionary<string, string> { ["Address"] = address }, protector);
        var problems = new List<string>();

        var providers = NotificationServices.CreateEnabled(new[]
        {
            Webhook("https://a/", true, here), Webhook("https://b/", false, here), Webhook("nonsense", true, here),
            Webhook("https://c/", true, elsewhere), new NotificationServiceSettings { Type = "FromTheFuture", Enabled = true },
        }, here, new HttpClient(new FakeHttp()), problems.Add);

        Assert.Single(providers);
        Assert.Equal(2, problems.Count);
        Assert.Empty(NotificationServices.CreateEnabled(null, here, new HttpClient(new FakeHttp()), problems.Add));
    }
}
