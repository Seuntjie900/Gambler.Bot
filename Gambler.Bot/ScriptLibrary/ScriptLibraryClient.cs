using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Gambler.Bot.ScriptLibrary
{
    public record LibraryVersion(Guid Id, int Revision, DateTime CreatedAtUtc);

    /// <summary>A script in the list of the library.</summary>
    public record LibraryListItem(Guid Id, string Name, string? DescriptionPreview, string? Author, string Language, string? Game, string? Site,
        int Upvotes, int Downvotes, DateTime CreatedAtUtc, LibraryVersion? NewestVersion);

    public record LibraryPage(IReadOnlyList<LibraryListItem> Items, int Page, int PageSize, int PageCount, int TotalCount);

    /// <summary>A script with its code.</summary>
    public record LibraryScript(Guid Id, string Name, string? Description, string? Author, string Language, string? Game, string? Site,
        int Upvotes, int Downvotes, DateTime CreatedAtUtc, LibraryVersion Version, string Body, string? Url);

    /// <summary>What to list. Null or empty means any.</summary>
    public record LibraryQuery(string? Search = null, string? Language = null, string? Game = null, string? Site = null, string Sort = "score", int Page = 1, int PageSize = 25);

    /// <summary>The library could not be read. The message can be shown to the user.</summary>
    public class ScriptLibraryException : Exception
    {
        public ScriptLibraryException(string message, Exception? inner = null) : base(message, inner) { }
    }

    /// <summary>
    /// Reads the public scripts of gambler.bot, without signing in. The contract is docs/bot-api.md of the website.
    /// </summary>
    public class ScriptLibraryClient
    {
        public static readonly Uri Website = new("https://gambler.bot/");

        /// <summary>The website takes scripts up to 500 000 characters; with escapes and versions the answer stays well below this.</summary>
        internal const int MaxAnswerBytes = 8 * 1024 * 1024;

        static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        readonly HttpClient http;
        readonly string userAgent;

        public ScriptLibraryClient(HttpClient http, string userAgent)
        {
            this.http = http ?? throw new ArgumentNullException(nameof(http));
            // the website refuses requests without one
            this.userAgent = string.IsNullOrWhiteSpace(userAgent) ? throw new ArgumentException("A user agent is needed.", nameof(userAgent)) : userAgent;
        }

        public static HttpClient CreateHttpClient() => new(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        })
        {
            BaseAddress = Website,
            Timeout = TimeSpan.FromSeconds(20),
            MaxResponseContentBufferSize = MaxAnswerBytes,
        };

        public async Task<LibraryPage> ListAsync(LibraryQuery query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);
            var address = new StringBuilder("api/v1/scripts?sort=").Append(Uri.EscapeDataString(query.Sort))
                .Append("&page=").Append(query.Page).Append("&pageSize=").Append(query.PageSize);
            void Add(string name, string? value)
            {
                if (!string.IsNullOrWhiteSpace(value))
                    address.Append('&').Append(name).Append('=').Append(Uri.EscapeDataString(value.Trim()));
            }
            Add("search", query.Search);
            Add("language", query.Language);
            Add("game", query.Game);
            Add("site", query.Site);
            LibraryPage page = await GetAsync<LibraryPage>(address.ToString(), cancellationToken).ConfigureAwait(false);
            return page.Items == null ? throw Unreadable() : page;
        }

        public async Task<LibraryScript> GetAsync(Guid id, CancellationToken cancellationToken = default)
        {
            LibraryScript script = await GetAsync<LibraryScript>($"api/v1/scripts/{id:D}", cancellationToken).ConfigureAwait(false);
            return script.Body == null || script.Version == null || string.IsNullOrEmpty(script.Language) || script.Id != id ? throw Unreadable() : script;
        }

        public async Task<IReadOnlyList<string>> LanguagesAsync(CancellationToken cancellationToken = default)
            => await GetAsync<string[]>("api/v1/scripts/languages", cancellationToken).ConfigureAwait(false);

        public async Task<IReadOnlyList<string>> GamesAsync(CancellationToken cancellationToken = default)
            => await GetAsync<string[]>("api/v1/scripts/games", cancellationToken).ConfigureAwait(false);

        public async Task<IReadOnlyList<string>> SitesAsync(CancellationToken cancellationToken = default)
            => await GetAsync<string[]>("api/v1/scripts/sites", cancellationToken).ConfigureAwait(false);

        /// <summary>The address if it is a page of the website, else null: an answer must not make the bot open anything else.</summary>
        public static Uri? WebsitePage(string? address)
            => Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort
                && uri.UserInfo.Length == 0 && string.Equals(uri.Host, Website.Host, StringComparison.OrdinalIgnoreCase) ? uri : null;

        async Task<T> GetAsync<T>(string address, CancellationToken cancellationToken) where T : class
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, address);
            request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
            request.Headers.Accept.ParseAdd("application/json");
            try
            {
                using HttpResponseMessage response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
                bool isJson = response.Content.Headers.ContentType?.MediaType is string type && type.EndsWith("json", StringComparison.OrdinalIgnoreCase);
                if (!response.IsSuccessStatusCode)
                    throw Refused(response, isJson);
                if (!isJson)
                    throw Unreadable();
                string text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                return JsonSerializer.Deserialize<T>(text, Json) ?? throw Unreadable();
            }
            catch (JsonException e)
            {
                throw Unreadable(e);
            }
            catch (HttpRequestException e)
            {
                throw new ScriptLibraryException("The script library could not be reached. Check the internet connection and try again.", e);
            }
            catch (IOException e)
            {
                throw new ScriptLibraryException("The connection to the script library was lost. Try again.", e);
            }
            catch (OperationCanceledException e) when (!cancellationToken.IsCancellationRequested)
            {
                throw new ScriptLibraryException("The script library did not answer in time. Try again later.", e);
            }
        }

        static ScriptLibraryException Refused(HttpResponseMessage response, bool isJson)
        {
            switch (response.StatusCode)
            {
                case HttpStatusCode.TooManyRequests:
                    TimeSpan? wait = response.Headers.RetryAfter?.Delta;
                    return new ScriptLibraryException(wait is TimeSpan w && w > TimeSpan.Zero
                        ? $"Too many requests to the script library. Try again in {Math.Ceiling(w.TotalSeconds):0} seconds."
                        : "Too many requests to the script library. Try again in a minute.");
                // without JSON it is not the library that says so, but a website without one
                case HttpStatusCode.NotFound when isJson:
                    return new ScriptLibraryException("This script is no longer in the library.");
                case HttpStatusCode.BadRequest when isJson:
                    return new ScriptLibraryException("The script library does not know this filter. Choose another one.");
                default:
                    return new ScriptLibraryException($"The script library is not available right now ({(int)response.StatusCode}). Try again later.");
            }
        }

        static ScriptLibraryException Unreadable(Exception? inner = null)
            => new("The script library gave an answer the bot does not understand. Try again later, or update the bot.", inner);
    }
}
