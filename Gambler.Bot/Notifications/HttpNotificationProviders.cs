using Gambler.Bot.Interfaces;
using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Gambler.Bot.Notifications
{
    /// <summary>
    /// Posts notifications as JSON. The addresses hold secrets (a Discord webhook, a Telegram token), so
    /// errors say what went wrong without the address, and never carry the original exception.
    /// </summary>
    public abstract class HttpNotificationProvider : INotificationProvider
    {
        readonly HttpClient http;

        protected HttpNotificationProvider(HttpClient http) => this.http = http ?? throw new ArgumentNullException(nameof(http));

        public abstract string Name { get; }

        public abstract Task SendAsync(string title, string message, CancellationToken cancellationToken);

        /// <summary>A client for these providers. Redirects are not followed: they could take a token elsewhere.</summary>
        public static HttpClient CreateClient() => new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        })
        {
            Timeout = TimeSpan.FromSeconds(15),
        };

        protected async Task PostAsync(Uri address, object body, CancellationToken cancellationToken, string? bearerToken = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, address)
            {
                Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
            };
            if (!string.IsNullOrEmpty(bearerToken))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
            try
            {
                // the answer to a success is not read: it does not matter, and can be anything
                using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                    return;
                int status = (int)response.StatusCode;
                string? detail = await ErrorDetailAsync(response.Content, cancellationToken).ConfigureAwait(false);
                throw new NotificationException(
                    $"{Name} refused the notification: {status} {response.StatusCode}{(detail == null ? "" : $" ({detail})")}.",
                    canRetry: status >= 500 || response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout,
                    RetryAfter(response.Headers.RetryAfter));
            }
            catch (HttpRequestException e)
            {
                string problem = e.HttpRequestError switch
                {
                    HttpRequestError.NameResolutionError => "the address was not found",
                    HttpRequestError.SecureConnectionError => "no secure connection could be made",
                    _ => "no connection could be made",
                };
                throw new NotificationException($"{Name} could not be reached: {problem}.", canRetry: true);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new NotificationException($"{Name} did not answer in time.", canRetry: true);
            }
        }

        /// <summary>What the service said about an error, if that is known to be safe to show.</summary>
        protected virtual Task<string?> ErrorDetailAsync(HttpContent answer, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

        static TimeSpan? RetryAfter(RetryConditionHeaderValue? value)
            => value?.Delta ?? (value?.Date is DateTimeOffset date ? date - DateTimeOffset.UtcNow : null);

        /// <exception cref="ArgumentException">Not a complete web address. The message does not repeat it.</exception>
        protected static Uri WebAddress(string? address, string problem, bool httpsOnly = false)
        {
            if (Uri.TryCreate(address?.Trim(), UriKind.Absolute, out Uri? uri)
                && (uri.Scheme == Uri.UriSchemeHttps || (!httpsOnly && uri.Scheme == Uri.UriSchemeHttp)))
                return uri;
            throw new ArgumentException(problem);
        }

        /// <summary>Cuts text to what the service accepts, without splitting a character in two.</summary>
        internal static string Shorten(string text, int limit)
        {
            if (text.Length <= limit)
                return text;
            int end = limit - 1;
            if (char.IsHighSurrogate(text[end - 1]))
                end--;
            return text.Substring(0, end) + "…";
        }
    }

    /// <summary>Posts <c>{"title", "message", "time"}</c> to an address of the user's own.</summary>
    public sealed class WebhookNotificationProvider : HttpNotificationProvider
    {
        readonly Uri address;

        public WebhookNotificationProvider(HttpClient http, string? address) : base(http)
            => this.address = WebAddress(address, "The webhook needs a complete address, starting with https:// or http://.");

        public override string Name => "Webhook";

        public override Task SendAsync(string title, string message, CancellationToken cancellationToken)
            => PostAsync(address, new { title, message, time = DateTimeOffset.UtcNow }, cancellationToken);
    }

    public sealed class DiscordNotificationProvider : HttpNotificationProvider
    {
        readonly Uri address;

        public DiscordNotificationProvider(HttpClient http, string? address) : base(http)
        {
            const string problem = "Discord needs a webhook address, starting with https://discord.com/api/webhooks/.";
            this.address = WebAddress(address, problem, httpsOnly: true);
            string host = this.address.Host;
            bool isDiscord = host is "discord.com" or "discordapp.com" || host.EndsWith(".discord.com", StringComparison.Ordinal);
            if (!isDiscord || !this.address.AbsolutePath.StartsWith("/api/", StringComparison.Ordinal))
                throw new ArgumentException(problem);
        }

        public override string Name => "Discord";

        // no mentions: text from a site must not be able to call everyone in the channel
        public override Task SendAsync(string title, string message, CancellationToken cancellationToken)
            => PostAsync(address, new { content = Shorten($"**{title}**\n{message}", 2000), allowed_mentions = new { parse = Array.Empty<string>() } }, cancellationToken);
    }

    public sealed class TelegramNotificationProvider : HttpNotificationProvider
    {
        readonly Uri address;
        readonly string chat;

        public TelegramNotificationProvider(HttpClient http, string? token, string? chat) : base(http)
        {
            token = token?.Trim() ?? "";
            this.chat = chat?.Trim() ?? "";
            if (!Regex.IsMatch(token, @"^[0-9]+:[A-Za-z0-9_-]+$"))
                throw new ArgumentException("Telegram needs the bot token that @BotFather gave, such as 123456:ABC-DEF.");
            if (this.chat.Length == 0)
                throw new ArgumentException("Telegram needs a chat ID.");
            address = new Uri($"https://api.telegram.org/bot{token}/sendMessage");
        }

        public override string Name => "Telegram";

        public override Task SendAsync(string title, string message, CancellationToken cancellationToken)
            => PostAsync(address, new { chat_id = chat, text = Shorten($"{title}\n{message}", 4096) }, cancellationToken);

        // such as "chat not found"; Telegram does not repeat the token here
        protected override async Task<string?> ErrorDetailAsync(HttpContent answer, CancellationToken cancellationToken)
        {
            try
            {
                await answer.LoadIntoBufferAsync(16 * 1024, cancellationToken).ConfigureAwait(false);
                using JsonDocument json = JsonDocument.Parse(await answer.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
                return json.RootElement.TryGetProperty("description", out JsonElement description) && description.ValueKind == JsonValueKind.String
                    ? Shorten(description.GetString()!, 200) : null;
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException or HttpRequestException)
            {
                return null;
            }
        }
    }

    public sealed class NtfyNotificationProvider : HttpNotificationProvider
    {
        public const string DefaultServer = "https://ntfy.sh";

        readonly Uri server;
        readonly string topic;
        readonly string? token;

        public NtfyNotificationProvider(HttpClient http, string? server, string? topic, string? token) : base(http)
        {
            this.server = WebAddress(string.IsNullOrWhiteSpace(server) ? DefaultServer : server, "The ntfy server needs a complete address, such as https://ntfy.sh.");
            this.topic = topic?.Trim() ?? "";
            if (!Regex.IsMatch(this.topic, "^[A-Za-z0-9_-]{1,64}$"))
                throw new ArgumentException("ntfy needs a topic of up to 64 letters, digits, - and _.");
            this.token = token?.Trim();
        }

        public override string Name => "ntfy";

        // ntfy counts bytes, up to 4096; longer messages would arrive as an attachment
        public override Task SendAsync(string title, string message, CancellationToken cancellationToken)
            => PostAsync(server, new { topic, title = Shorten(title, 200), message = Shorten(message, 1300) }, cancellationToken, token);
    }
}
