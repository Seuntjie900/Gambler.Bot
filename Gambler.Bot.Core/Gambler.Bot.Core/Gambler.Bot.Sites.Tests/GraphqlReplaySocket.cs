using Gambler.Bot.Core.SiteClient;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Gambler.Bot.Sites.Tests;

/// <summary>An operation a site sent over the socket.</summary>
public sealed record SentOperation(string Id, string Query, JsonElement Variables);

/// <summary>
/// A graphql-transport-ws socket that answers from canned data. Operations are matched on a word in
/// their query; several answers are given in turn, then the last one repeats.
/// </summary>
public sealed class GraphqlReplaySocket : ISiteSocket
{
    readonly List<(string Word, Queue<string> Answers)> answers = new();

    public SiteSocketState State { get; private set; } = SiteSocketState.Closed;
    public List<SentOperation> Operations { get; } = new();

    public event EventHandler<SiteSocketMessageEventArgs>? MessageReceived;
    public event EventHandler<SiteSocketErrorEventArgs>? Error { add { } remove { } }
    public event EventHandler? Opened;
    public event EventHandler? Closed;

    /// <summary>Answers operations containing <paramref name="word"/> with these payloads: {"data":...} or {"errors":...}.</summary>
    public GraphqlReplaySocket On(string word, params string[] payloads)
    {
        answers.Add((word, new Queue<string>(payloads)));
        return this;
    }

    public IReadOnlyList<SentOperation> SentTo(string word)
    {
        lock (Operations)
            return Operations.Where(o => o.Query.Contains(word)).ToList();
    }

    public void Open()
    {
        State = SiteSocketState.Open;
        Opened?.Invoke(this, EventArgs.Empty);
    }

    public void Close()
    {
        State = SiteSocketState.Closed;
        Closed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose() => State = SiteSocketState.Closed;

    public void Send(string message)
    {
        JsonElement sent = JsonDocument.Parse(message).RootElement;
        switch (sent.GetProperty("type").GetString())
        {
            case "connection_init":
                Receive("""{"type":"connection_ack"}""");
                break;
            case "subscribe":
                string id = sent.GetProperty("id").GetString()!;
                JsonElement payload = sent.GetProperty("payload");
                string query = payload.GetProperty("query").GetString()!;
                string? answer = null;
                lock (Operations)
                {
                    Operations.Add(new SentOperation(id, query, payload.TryGetProperty("variables", out var variables) ? variables : default));
                    var queue = answers.FirstOrDefault(a => query.Contains(a.Word)).Answers;
                    if (queue != null)
                        answer = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
                }
                if (answer != null)
                    Receive(new JsonObject { ["id"] = id, ["type"] = "next", ["payload"] = JsonNode.Parse(answer) }.ToJsonString());
                break;
        }
    }

    /// <summary>Sends another payload to the subscription containing <paramref name="word"/>.</summary>
    public void Push(string word, string payload) =>
        Receive(new JsonObject { ["id"] = SentTo(word).Last().Id, ["type"] = "next", ["payload"] = JsonNode.Parse(payload) }.ToJsonString());

    void Receive(string message) => MessageReceived?.Invoke(this, new SiteSocketMessageEventArgs(message));
}
