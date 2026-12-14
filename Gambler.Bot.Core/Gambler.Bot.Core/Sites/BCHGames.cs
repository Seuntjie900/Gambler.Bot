using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Helpers;
using Gambler.Bot.Core.Sites.Classes;
using Gambler.Bot.Core.SiteClient;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;using System.Threading;
using System.Threading.Tasks;

namespace Gambler.Bot.Core.Sites
{
    /// <summary>
    /// bch.games. Everything (queries, mutations and subscriptions) runs over a single
    /// graphql-ws ("graphql-transport-ws" subprotocol) websocket at /api/graphql. Authentication is
    /// per-socket: after connection_ack, run the <c>authenticate(authToken)</c> query with the token
    /// the web client keeps in localStorage under <c>auth_token_v1</c>.
    ///
    /// Dice: mode is RollOver/RollUnder, dividingPoint is on a 0..99.99 scale, 2% house edge.
    /// Result = floor(f * 10000) / 100 where f is built from the first 4 bytes of
    /// HMAC_SHA256(key: serverSeed, msg: "{clientSeed}:{nonce}:0").
    /// </summary>
    public class BCHGames : BaseSite, iDice, iLimbo, iCrash
    {
        const string GraphqlProtocol = "graphql-transport-ws";
        // The API works in whole satoshis: bet amount, profit and balance are all satoshi values.
        const decimal SatoshisPerBch = 100_000_000m;        static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(30);

        ISiteSocket Sock;
        TaskCompletionSource<bool> connectionAck;
        readonly ConcurrentDictionary<string, PendingOperation> pending = new ConcurrentDictionary<string, PendingOperation>();
        readonly ConcurrentDictionary<string, Action<JsonElement>> subscriptions = new ConcurrentDictionary<string, Action<JsonElement>>();
        Timer pingTimer;
        bool isBch;
        string authToken;
        string serverHash;
        string clientSeed;

        public DiceConfig DiceSettings { get; set; }
        public LimboConfig LimboSettings { get; set; }
        public CrashConfig CrashSettings { get; set; }

        public BCHGames(ILogger logger) : base(logger)
        {
            StaticLoginParams = new LoginParameter[] { new LoginParameter("API Key", true, true, false, true),};
            IsEnabled = true;
            this.SiteAbbreviation = "BCH";
            this.SiteName = "BCHGames";
            this.SiteURL = "https://bch.games/play/Seuntjie";
            this.Stats = new SiteStats();
            this.TipUsingName = true;
            this.AutoInvest = false;
            this.AutoWithdraw = false;
            this.CanChangeSeed = true;
            this.CanChat = false;
            this.CanGetSeed = false;
            this.CanRegister = false;
            this.CanSetClientSeed = true;
            this.CanTip = false;
            this.CanVerify = true;
            this.Currencies = new string[] { "bch" };

            SupportedGames = new Games[] { Games.Dice, Games.Limbo };
            CurrentCurrency = "bch";
            // The site's round finder keeps the bet id in router state, not the URL, so there is no per-bet link.
            this.DiceBetURL = "https://bch.games/game/find";
            DiceSettings = new DiceConfig() { Edge = 2, MaxRoll = 99.99m };
            LimboSettings = new LimboConfig() { Edge = 2, MaxPayout = 1000000 };
            CrashSettings = new CrashConfig() { Edge = 1, IsMultiplayer = true };
            NonceBased = true;
            this.Mirrors.Add("https://bch.games");
            AffiliateCode = "/play/Seuntjie";
            SupportsBrowserLogin = true;
            SupportsNormalLogin = false;
        }

        #region login / connection

        protected override Task<bool> _Login(LoginParamValue[] LoginParams)
        {
            throw new NotImplementedException();
        }

        protected override async Task<bool> _BrowserLogin()
        {
            try
            {
                var cookies = await CallBypassRequired(URLInUse + AffiliateCode, ["cf_clearance="], false, "/sounds/bet3.mp3", "localStorage.getItem('auth_token_v1')");
                // localStorage holds the token JSON-encoded, and the script result is JSON-encoded again.
                authToken = cookies.scriptResponse?.Replace("\"", "").Replace("\\", "");
                if (string.IsNullOrEmpty(authToken) || authToken == "null")
                {
                    callLoginFinished(false);
                    return false;
                }

                var wscookies = new List<KeyValuePair<string, string>>();
                foreach (Cookie c in cookies.Cookies.GetCookies(new Uri(URLInUse)))
                    wscookies.Add(new KeyValuePair<string, string>(c.Name, c.Value));

                Client = await CreateClientAsync(new SiteClientOptions { BaseAddress = new Uri(URLInUse + AffiliateCode), Cookies = cookies.Cookies, Headers = cookies.Headers, UserAgent = cookies.UserAgent });

                if (!await OpenSocket(wscookies, cookies.Headers.ToList(), cookies.UserAgent))
                {
                    callLoginFinished(false);
                    return false;
                }

                var auth = await SendOperation(
                    "query Authenticate($authToken: String!) { authenticate(authToken: $authToken) { _id username authToken } }",
                    new { authToken });
                var account = auth.GetProperty("authenticate");
                // The server may hand back a refreshed token.
                if (account.TryGetProperty("authToken", out var newToken) && newToken.ValueKind == JsonValueKind.String)
                    authToken = newToken.GetString();

                await SubscribeBalance();
                await RefreshServerSeed();
                clientSeed = GenerateNewClientSeed();
                isBch = true;

                callLoginFinished(true);
                return true;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex.ToString());
                CloseSocket();
                callLoginFinished(false);
                return false;
            }
        }

        async Task<bool> OpenSocket(List<KeyValuePair<string, string>> wscookies, List<KeyValuePair<string, string>> headers, string userAgent)
        {
            CloseSocket();
            connectionAck = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            Sock = Client.CreateSocket(new SiteSocketOptions
            {
                Url = new Uri($"{URLInUse.Replace("https://", "wss://")}/api/graphql"),
                // Without the subprotocol the server closes the socket (4406).
                Protocol = GraphqlProtocol,
                Cookies = wscookies,
                // Handshake headers are set by the socket itself; resending the browser's breaks it.
                Headers = headers?.Where(h => !IsHandshakeHeader(h.Key)).ToList(),
                UserAgent = userAgent,
                Origin = URLInUse
            });
            Sock.Opened += Sock_Opened;
            Sock.Error += Sock_Error;
            Sock.MessageReceived += Sock_MessageReceived;
            Sock.Closed += Sock_Closed;
            Sock.Open();

            var done = await Task.WhenAny(connectionAck.Task, Task.Delay(OperationTimeout));
            if (done != connectionAck.Task || !connectionAck.Task.Result)
            {
                _logger?.LogError("BCHGames: no connection_ack from server");
                return false;
            }

            // Mirror the web client's 5s keepalive.
            pingTimer = new Timer(_ => SafeSend(new JsonObject { ["type"] = "ping" }), null, 5000, 5000);
            return true;
        }

        static bool IsHandshakeHeader(string name)
        {
            name = name.ToLowerInvariant();
            return name.StartsWith("sec-websocket") || name == "host" || name == "connection" || name == "upgrade"
                || name == "cookie" || name == "user-agent" || name == "origin" || name == "content-length";
        }

        void CloseSocket()
        {
            pingTimer?.Dispose();
            pingTimer = null;
            if (Sock != null)
            {
                Sock.Opened -= Sock_Opened;
                Sock.Error -= Sock_Error;
                Sock.MessageReceived -= Sock_MessageReceived;
                Sock.Closed -= Sock_Closed;
                Sock.Dispose();
                Sock = null;
            }
            FailAllPending(new Exception("Socket closed"));
            subscriptions.Clear();
        }

        protected override void _Disconnect()
        {
            isBch = false;
            CloseSocket();
        }

        public override void SetProxy(ProxyDetails ProxyInfo)
        {
            throw new NotImplementedException();
        }

        #endregion

        #region graphql-ws transport

        class PendingOperation
        {
            public TaskCompletionSource<JsonElement> Tcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        void SafeSend(JsonObject message)
        {
            try
            {
                if (Sock?.State == SiteSocketState.Open)
                    Sock.Send(message.ToJsonString());
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
            }
        }

        /// <summary>
        /// Runs a query or mutation over the socket and returns its <c>data</c>. Throws
        /// <see cref="BchGraphqlException"/> when the server reports errors.
        /// </summary>
        async Task<JsonElement> SendOperation(string query, object variables, TimeSpan? timeout = null)
        {
            if (Sock?.State != SiteSocketState.Open)
                throw new InvalidOperationException("BCHGames socket is not open");

            string id = Guid.NewGuid().ToString();
            var op = new PendingOperation();
            pending[id] = op;
            try
            {
                Sock.Send(BuildSubscribe(id, query, variables));
                var done = await Task.WhenAny(op.Tcs.Task, Task.Delay(timeout ?? OperationTimeout));
                if (done != op.Tcs.Task)
                {
                    SafeSend(new JsonObject { ["id"] = id, ["type"] = "complete" });
                    throw new TimeoutException("BCHGames operation timed out");
                }
                return await op.Tcs.Task;
            }
            finally
            {
                pending.TryRemove(id, out _);
            }
        }

        string Subscribe(string query, object variables, Action<JsonElement> onData)
        {
            string id = Guid.NewGuid().ToString();
            subscriptions[id] = onData;
            Sock.Send(BuildSubscribe(id, query, variables));
            return id;
        }

        static string BuildSubscribe(string id, string query, object variables)
        {
            var payload = new JsonObject { ["query"] = query };
            if (variables != null)
                payload["variables"] = JsonSerializer.SerializeToNode(variables);
            return new JsonObject { ["id"] = id, ["type"] = "subscribe", ["payload"] = payload }.ToJsonString();
        }

        void FailAllPending(Exception e)
        {
            foreach (var kv in pending)
                kv.Value.Tcs.TrySetException(e);
        }

        private void Sock_MessageReceived(object sender, SiteSocketMessageEventArgs e)
        {
            try
            {
                using var doc = JsonDocument.Parse(e.Message);
                var root = doc.RootElement;
                string type = root.GetProperty("type").GetString();
                string id = root.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;

                switch (type)
                {
                    case "connection_ack":
                        connectionAck?.TrySetResult(true);
                        break;
                    case "ping":
                        SafeSend(new JsonObject { ["type"] = "pong" });
                        break;
                    case "pong":
                        break;
                    case "next":
                        {
                            var payload = root.GetProperty("payload");
                            if (id != null && pending.TryGetValue(id, out var op))
                            {
                                if (payload.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0)
                                    op.Tcs.TrySetException(new BchGraphqlException(errors.Clone()));
                                else
                                    op.Tcs.TrySetResult(payload.GetProperty("data").Clone());
                            }
                            else if (id != null && subscriptions.TryGetValue(id, out var handler)
                                && payload.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
                            {
                                handler(data.Clone());
                            }
                            break;
                        }
                    case "error":
                        if (id != null && pending.TryGetValue(id, out var errOp))
                            errOp.Tcs.TrySetException(new BchGraphqlException(root.GetProperty("payload").Clone()));
                        else
                            _logger?.LogError($"BCHGames subscription error: {e.Message}");
                        if (id != null)
                            subscriptions.TryRemove(id, out _);
                        break;
                    case "complete":
                        if (id != null)
                        {
                            subscriptions.TryRemove(id, out _);
                            // The socket raises messages on different threads, so this "complete" can be
                            // handled before the "next" that carries the result. Only fail if the result
                            // still hasn't been set after a grace period.
                            if (pending.TryGetValue(id, out var cOp))
                                _ = FailIfNoResultAsync(id, cOp);
                        }
                        break;
                    default:
                        _logger?.LogDebug($"BCHGames unhandled message: {e.Message}");
                        break;
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex.ToString());
            }
        }

        static async Task FailIfNoResultAsync(string id, PendingOperation op)
        {
            await Task.Delay(2000);
            op.Tcs.TrySetException(new Exception($"Operation {id} completed without a result"));
        }

        private void Sock_Opened(object sender, EventArgs e)
        {
            // No connectionParams: the web client sends a bare connection_init and authenticates afterwards.
            SafeSend(new JsonObject { ["type"] = "connection_init" });
        }

        private void Sock_Closed(object sender, EventArgs e)
        {
            _logger?.LogDebug("BCHGames socket closed");
            connectionAck?.TrySetResult(false);
            FailAllPending(new Exception("Socket closed"));
            if (isBch)
            {
                isBch = false;
                callError("Connection to bch.games was closed.", true, ErrorType.Unknown);
            }
        }

        private void Sock_Error(object sender, SiteSocketErrorEventArgs e)
        {
            _logger?.LogError(e.Exception?.ToString());
        }

        #endregion

        #region stats / seeds

        async Task SubscribeBalance()
        {
            var firstUpdate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Subscribe("subscription { balance { after before } }", null, data =>
            {
                var bal = data.GetProperty("balance");
                if (bal.TryGetProperty("after", out var after) && after.ValueKind == JsonValueKind.Number)
                {
                    Stats.Balance = after.GetDecimal() / SatoshisPerBch;
                    callStatsUpdated(Stats);
                }
                firstUpdate.TrySetResult(true);
            });
            // The server pushes the current balance on subscribe; don't block login if it doesn't.
            await Task.WhenAny(firstUpdate.Task, Task.Delay(5000));
        }

        async Task RefreshServerSeed()
        {
            var data = await SendOperation("query { activeSinglePlayerGameBetServerSeed { hash betsMade } }", null);
            var seed = data.GetProperty("activeSinglePlayerGameBetServerSeed");
            if (seed.ValueKind == JsonValueKind.Object)
                serverHash = seed.GetProperty("hash").GetString();
        }

        protected override Task<SiteStats> _UpdateStats()
        {
            // There is no account stats query; balance arrives via the subscription and the rest
            // is tracked locally from bets.
            return Task.FromResult(Stats);
        }

        protected override async Task<SeedDetails> _ResetSeed()
        {
            try
            {
                var data = await SendOperation(
                    "mutation { rotateSinglePlayerGameBetServerSeed { current { hash } previous { hash value betsMade } } }", null);
                var result = data.GetProperty("rotateSinglePlayerGameBetServerSeed");
                var current = result.GetProperty("current");
                var previous = result.GetProperty("previous");
                string previousClient = clientSeed;
                serverHash = current.GetProperty("hash").GetString();
                clientSeed = GenerateNewClientSeed();
                return new SeedDetails
                {
                    ServerHash = serverHash,
                    ClientSeed = clientSeed,
                    PreviousHash = previous.ValueKind == JsonValueKind.Object ? previous.GetProperty("hash").GetString() : null,
                    PreviousServer = previous.ValueKind == JsonValueKind.Object ? previous.GetProperty("value").GetString() : null,
                    PreviousClient = previousClient,
                    Nonce = 0
                };
            }
            catch (BchGraphqlException e)
            {
                // The mutation takes an optional captcha argument; the server may insist on it.
                callError("Could not rotate seed: " + e.Message, false, ErrorType.ResetSeed);
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                callError("Could not rotate seed.", false, ErrorType.ResetSeed);
            }
            return null;
        }

        protected override Task<string> _SetClientSeed(string ClientSeed)
        {
            // The client seed is sent with every bet, so it only needs to be stored.
            clientSeed = ClientSeed;
            return Task.FromResult(clientSeed);
        }

        protected override IGameResult _GetLucky(string ServerSeed, string ClientSeed, int Nonce, Games Game)
        {
            if (Game != Games.Dice && Game != Games.Limbo)
                return null;
            string hex = Hash.HMAC256($"{ClientSeed}:{Nonce}:0", ServerSeed);
            decimal f = 0;
            decimal divisor = 1;
            for (int i = 0; i < 4; i++)
            {
                divisor *= 256;
                f += Convert.ToInt32(hex.Substring(i * 2, 2), 16) / divisor;
            }
            if (Game == Games.Dice)
                return new DiceResult { Roll = Math.Floor(f * 10000m) / 100m };

            // Target: max(1e8 / (floor(f * 1e8) + 1) * (1 - edge), 1), floored to 2 decimals.
            decimal scale = 100_000_000m;
            decimal multiplier = Math.Max(scale / (Math.Floor(f * scale) + 1) * (1 - LimboSettings.Edge / 100m), 1);
            return new LimboResult { Result = Math.Floor(multiplier * 100m) / 100m };
        }

        #endregion

        #region games

        const string DiceMutation =
            "mutation PlayDice($amount: Float!, $clientSeed: String!, $dividingPoint: Float!, $mode: DiceGameMode!) {" +
            " playDice(amount: $amount, clientSeed: $clientSeed, dividingPoint: $dividingPoint, mode: $mode) {" +
            " id isWin profit amount multiplier" +
            " details { __typename ... on DiceGameDetails { result dividingPoint mode } }" +
            " provablyFair { clientSeed nonce serverSeed { hash } } } }";

        public async Task<DiceBet> PlaceDiceBet(PlaceDiceBet BetDetails)
        {
            try
            {
                string seed = clientSeed ??= GenerateNewClientSeed();
                // Bot convention: low wins below Chance, high wins above MaxRoll - Chance.
                decimal dividingPoint = BetDetails.High
                    ? DiceSettings.MaxRoll - BetDetails.Chance
                    : BetDetails.Chance;
                dividingPoint = Math.Round(dividingPoint, 2, MidpointRounding.AwayFromZero);

                // The server rejects fractional satoshis ("precision" error).
                long satoshis = (long)Math.Round(BetDetails.Amount * SatoshisPerBch, 0, MidpointRounding.AwayFromZero);
                if (satoshis < 1)
                {
                    callError("Bet amount is below 1 satoshi.", false, ErrorType.BetTooLow);
                    return null;
                }

                var data = await SendOperation(DiceMutation, new
                {
                    amount = satoshis,
                    clientSeed = seed,
                    dividingPoint,
                    mode = BetDetails.High ? "RollOver" : "RollUnder"
                });

                var r = data.GetProperty("playDice");
                var details = r.GetProperty("details");
                var pf = r.GetProperty("provablyFair");
                bool high = details.GetProperty("mode").GetString() == "RollOver";
                decimal dp = details.GetProperty("dividingPoint").GetDecimal();

                DiceBet bet = new DiceBet()
                {
                    Guid = BetDetails.GUID,
                    BetID = r.GetProperty("id").GetDecimal().ToString("0", CultureInfo.InvariantCulture),
                    TotalAmount = r.GetProperty("amount").GetDecimal() / SatoshisPerBch,
                    Profit = r.GetProperty("profit").GetDecimal() / SatoshisPerBch,
                    IsWin = r.GetProperty("isWin").GetBoolean(),
                    Roll = details.GetProperty("result").GetDecimal(),
                    High = high,
                    Chance = high ? DiceSettings.MaxRoll - dp : dp,
                    DateValue = DateTime.Now,
                    ClientSeed = pf.GetProperty("clientSeed").GetString(),
                    Nonce = pf.GetProperty("nonce").GetInt64(),
                    ServerHash = pf.GetProperty("serverSeed").GetProperty("hash").GetString(),
                    Currency = CurrentCurrency,
                    Edge = DiceSettings.Edge,
                };
                serverHash = bet.ServerHash;

                if (bet.IsWin) Stats.Wins++; else Stats.Losses++;
                Stats.Bets++;
                Stats.Wagered += bet.TotalAmount;
                Stats.Profit += bet.Profit;
                // Stats.Balance is not touched here: the balance subscription pushes the new balance for
                // every bet, so adding profit as well would count it twice.
                callBetFinished(bet);
                return bet;
            }
            catch (BchGraphqlException e)
            {
                _logger?.LogWarning($"BCHGames bet rejected: {e.Errors}");
                callError(e.Message, false, ClassifyError(e.Message));
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                callError("Bet failed: " + e.Message, false, ErrorType.Unknown);
            }
            return null;
        }

        static ErrorType ClassifyError(string message)
        {
            string m = message.ToLowerInvariant();
            if (m.Contains("balance") || m.Contains("insufficient") || m.Contains("not enough"))
                return ErrorType.BalanceTooLow;
            if (m.Contains("minimum") || m.Contains("too low") || m.Contains("too small"))
                return ErrorType.BetTooLow;
            if (m.Contains("invalid") || m.Contains("dividing") || m.Contains("maximum") || m.Contains("max"))
                return ErrorType.InvalidBet;
            return ErrorType.Unknown;
        }

        const string TargetMutation =
            "mutation PlayTarget($amount: Float!, $clientSeed: String!, $targetMultiplier: Float!) {" +
            " playTarget(amount: $amount, clientSeed: $clientSeed, targetMultiplier: $targetMultiplier) {" +
            " id isWin profit amount multiplier" +
            " details { __typename ... on TargetGameDetails { result targetMultiplier } }" +
            " provablyFair { clientSeed nonce serverSeed { hash } } } }";

        /// <summary>The site's "Target" game is a limbo game.</summary>
        public async Task<LimboBet> PlaceLimboBet(PlaceLimboBet BetDetails)
        {
            try
            {
                string seed = clientSeed ??= GenerateNewClientSeed();
                long satoshis = (long)Math.Round(BetDetails.Amount * SatoshisPerBch, 0, MidpointRounding.AwayFromZero);
                if (satoshis < 1)
                {
                    callError("Bet amount is below 1 satoshi.", false, ErrorType.BetTooLow);
                    return null;
                }
                decimal target = Math.Round(BetDetails.Payout, 2, MidpointRounding.AwayFromZero);

                var data = await SendOperation(TargetMutation, new
                {
                    amount = satoshis,
                    clientSeed = seed,
                    targetMultiplier = target
                });

                var r = data.GetProperty("playTarget");
                var details = r.GetProperty("details");
                var pf = r.GetProperty("provablyFair");

                LimboBet bet = new LimboBet()
                {
                    Guid = BetDetails.GUID,
                    BetID = r.GetProperty("id").GetDecimal().ToString("0", CultureInfo.InvariantCulture),
                    TotalAmount = r.GetProperty("amount").GetDecimal() / SatoshisPerBch,
                    Profit = r.GetProperty("profit").GetDecimal() / SatoshisPerBch,
                    IsWin = r.GetProperty("isWin").GetBoolean(),
                    Result = details.GetProperty("result").GetDecimal(),
                    Payout = details.GetProperty("targetMultiplier").GetDecimal(),
                    DateValue = DateTime.Now,
                    ClientSeed = pf.GetProperty("clientSeed").GetString(),
                    Nonce = pf.GetProperty("nonce").GetInt64(),
                    ServerHash = pf.GetProperty("serverSeed").GetProperty("hash").GetString(),
                    Currency = CurrentCurrency,
                    Edge = LimboSettings.Edge,
                };
                serverHash = bet.ServerHash;

                if (bet.IsWin) Stats.Wins++; else Stats.Losses++;
                Stats.Bets++;
                Stats.Wagered += bet.TotalAmount;
                Stats.Profit += bet.Profit;
                callBetFinished(bet);
                return bet;
            }
            catch (BchGraphqlException e)
            {
                _logger?.LogWarning($"BCHGames bet rejected: {e.Errors}");
                callError(e.Message, false, ClassifyError(e.Message));
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                callError("Bet failed: " + e.Message, false, ErrorType.Unknown);
            }
            return null;
        }

        public Task<CrashBet> PlaceCrashBet(PlaceCrashBet BetDetails)
        {
            throw new NotImplementedException();
        }

        #endregion
    }

    public class BchGraphqlException : Exception
    {
        public JsonElement Errors { get; }

        public BchGraphqlException(JsonElement errors) : base(ExtractMessage(errors))
        {
            Errors = errors;
        }

        static string ExtractMessage(JsonElement errors)
        {
            if (errors.ValueKind == JsonValueKind.Array)
            {
                var msgs = errors.EnumerateArray()
                    .Select(e => e.TryGetProperty("message", out var m) ? m.GetString() : e.ToString())
                    .Where(m => !string.IsNullOrEmpty(m));
                return string.Join("; ", msgs);
            }
            return errors.ToString();
        }
    }
}
