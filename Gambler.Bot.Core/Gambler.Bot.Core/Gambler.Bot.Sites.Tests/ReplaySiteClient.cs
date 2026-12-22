using Gambler.Bot.Core.SiteClient;
using System.Net;
using System.Text;

namespace Gambler.Bot.Sites.Tests;

/// <summary>A request a site sent, as the replay client saw it.</summary>
public sealed record SentRequest(HttpMethod Method, string Path, string? Body, IReadOnlyDictionary<string, string> Headers);

/// <summary>
/// An <see cref="ISiteClient"/> that answers from canned responses instead of the network, and
/// records every request. Responses are matched on method and path (relative to the base
/// address, without the query string); a path given several responses returns them in turn and
/// then repeats the last. Anything unmatched gets a 404 and is listed in <see cref="Unexpected"/>.
/// </summary>
public sealed class ReplaySiteClient : ISiteClient
{
    readonly Dictionary<(string Method, string Path), Queue<Func<SentRequest, HttpResponseMessage>>> responses = new();
    readonly object gate = new();

    public Uri BaseAddress { get; set; } = new("https://replay.invalid/");
    public IDictionary<string, string> DefaultHeaders { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public List<SentRequest> Requests { get; } = new();
    public List<SentRequest> Unexpected { get; } = new();
    public bool Disposed { get; private set; }

    /// <summary>Answers <paramref name="method"/> <paramref name="path"/> with a JSON body.</summary>
    public ReplaySiteClient On(HttpMethod method, string path, string json, HttpStatusCode status = HttpStatusCode.OK)
        => On(method, path, _ => new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") });

    /// <summary>Answers with a response built from the request.</summary>
    public ReplaySiteClient On(HttpMethod method, string path, Func<SentRequest, HttpResponseMessage> respond)
    {
        lock (gate)
        {
            var key = (method.Method, Normalise(path));
            if (!responses.TryGetValue(key, out var queue))
                responses[key] = queue = new Queue<Func<SentRequest, HttpResponseMessage>>();
            queue.Enqueue(respond);
        }
        return this;
    }

    /// <summary>The requests sent to a path, in order.</summary>
    public IReadOnlyList<SentRequest> SentTo(string path)
    {
        lock (gate)
            return Requests.Where(r => r.Path == Normalise(path)).ToList();
    }

    public Task<HttpResponseMessage> GetAsync(string uri, CancellationToken ct = default)
        => SendAsync(new HttpRequestMessage(HttpMethod.Get, uri), ct);

    public Task<HttpResponseMessage> PostAsync(string uri, HttpContent content, CancellationToken ct = default)
        => SendAsync(new HttpRequestMessage(HttpMethod.Post, uri) { Content = content }, ct);

    public async Task<string> GetStringAsync(string uri, CancellationToken ct = default)
    {
        HttpResponseMessage response = await GetAsync(uri, ct);
        response.EnsureSuccessStatusCode(); // as HttpClient.GetStringAsync does
        return await response.Content.ReadAsStringAsync(ct);
    }

    public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(Disposed, this);
        string? body = request.Content == null ? null : await request.Content.ReadAsStringAsync(ct);
        var headers = new Dictionary<string, string>(DefaultHeaders, StringComparer.OrdinalIgnoreCase);
        foreach (var header in request.Headers)
            headers[header.Key] = string.Join(",", header.Value);
        var sent = new SentRequest(request.Method, Normalise(request.RequestUri!.ToString()), body, headers);
        Func<SentRequest, HttpResponseMessage>? respond = null;
        lock (gate)
        {
            Requests.Add(sent);
            if (responses.TryGetValue((sent.Method.Method, sent.Path), out var queue) && queue.Count > 0)
                respond = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
            else
                Unexpected.Add(sent);
        }
        return respond?.Invoke(sent) ?? new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("no replay for " + sent.Path) };
    }

    /// <summary>Makes the sockets the site opens; without one, opening a socket fails.</summary>
    public Func<SiteSocketOptions, ISiteSocket>? Sockets { get; set; }

    public ISiteSocket CreateSocket(SiteSocketOptions options)
        => Sockets?.Invoke(options) ?? throw new NotSupportedException("This replay has no sockets.");

    public Task<CookieContainer> GetCookiesAsync(Uri uri) => Task.FromResult(new CookieContainer());

    public void Dispose() => Disposed = true;

    string Normalise(string uri)
    {
        string path = Uri.TryCreate(uri, UriKind.Absolute, out Uri? absolute) && absolute.Scheme.StartsWith("http")
            ? BaseAddress.MakeRelativeUri(absolute).ToString()
            : uri;
        int query = path.IndexOf('?');
        if (query >= 0)
            path = path[..query];
        return path.Trim('/');
    }
}

/// <summary>Hands sites a <see cref="ReplaySiteClient"/> instead of a real one.</summary>
public sealed class ReplaySiteClientFactory(ReplaySiteClient client) : ISiteClientFactory
{
    public List<SiteClientOptions> Created { get; } = new();

    public Task<ISiteClient> CreateClientAsync(SiteClientOptions options)
    {
        Created.Add(options);
        if (options.BaseAddress != null)
            client.BaseAddress = options.BaseAddress;
        if (options.Headers != null)
            foreach (var header in options.Headers)
                client.DefaultHeaders[header.Key] = header.Value;
        return Task.FromResult<ISiteClient>(client);
    }
}
