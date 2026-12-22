using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.HiLo;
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
    public class BCHGames : BaseSite, iDice, iLimbo, iCrash, iHiLo
    {
        const string GraphqlProtocol = "graphql-transport-ws";
        // The API works in whole satoshis: bet amount, profit and balance are all satoshi values.
        const decimal SatoshisPerBch = 100_000_000m;        static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(30);

        ISiteSocket Sock;
        TaskCompletionSource<bool> connectionAck;
        readonly ConcurrentDictionary<string, PendingOperation> pending = new ConcurrentDictionary<string, PendingOperation>();
        readonly ConcurrentDictionary<string, Action<JsonElement>> subscriptions = new ConcurrentDictionary<string, Action<JsonElement>>();
        Timer pingTimer;
        // True while the user is logged in, including while a dropped socket is being reconnected.
        bool isBch;
        string authToken;
        // What the socket needs to connect, kept from the browser login so a dropped socket can be
        // reopened without going through the browser again.
        List<KeyValuePair<string, string>> savedCookies;
        List<KeyValuePair<string, string>> savedHeaders;
        string savedUserAgent;
        readonly object reconnectLock = new object();
        Task<bool> reconnectTask;
        static readonly TimeSpan[] ReconnectDelays = { TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(10) };
        string serverHash;
        string clientSeed;

        public DiceConfig DiceSettings { get; set; }
        public LimboConfig LimboSettings { get; set; }
        public CrashConfig CrashSettings { get; set; }
        public HiLoConfig HiLoSettings { get; set; }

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
            this.CanChangeSeed = false; // the site wants a captcha for it since December 2026
            this.CanChat = false;
            this.CanGetSeed = false;
            this.CanRegister = false;
            this.CanSetClientSeed = true;
            this.CanTip = false;
            this.CanVerify = true;
            this.Currencies = new string[] { "bch" };

            SupportedGames = new Games[] { Games.Dice, Games.Limbo, Games.Crash, Games.HiLo };
            CurrentCurrency = "bch";
            // The site's round finder keeps the bet id in router state, not the URL, so there is no per-bet link.
            this.DiceBetURL = "https://bch.games/game/find";
            DiceSettings = new DiceConfig() { Edge = 2, MaxRoll = 99.99m };
            LimboSettings = new LimboConfig() { Edge = 2, MaxPayout = 1000000 };
            CrashSettings = new CrashConfig() { Edge = 1, IsMultiplayer = true };
            HiLoSettings = new HiLoConfig() { Edge = 3 };
            NonceBased = true;
            this.Mirrors.Add("https://bch.games");
            AffiliateCode = "/play/Seuntjie";
            SupportsBrowserLogin = true;
            NeedsBrowserBypass = true;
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
                if (!await LoadBrowserSession() || !await ConnectAndAuthenticate())
                {
                    CloseSocket();
                    callLoginFinished(false);
                    return false;
                }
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

        /// <summary>
        /// Opens the site in the browser to get the auth token, cookies and headers, and creates the
        /// HTTP client. Returns false when no token could be read.
        /// </summary>
        async Task<bool> LoadBrowserSession()
        {
            var cookies = await CallBypassRequired(URLInUse + AffiliateCode, ["cf_clearance="], false, "/sounds/bet3.mp3", "localStorage.getItem('auth_token_v1')");
            if (cookies == null)
                return false;
            // localStorage holds the token JSON-encoded, and the script result is JSON-encoded again.
            string token = cookies.scriptResponse?.Replace("\"", "").Replace("\\", "");
            if (string.IsNullOrEmpty(token) || token == "null")
                return false;
            authToken = token;

            var wscookies = new List<KeyValuePair<string, string>>();
            foreach (Cookie c in cookies.Cookies.GetCookies(new Uri(URLInUse)))
                wscookies.Add(new KeyValuePair<string, string>(c.Name, c.Value));
            savedCookies = wscookies;
            savedHeaders = cookies.Headers?.ToList();
            savedUserAgent = cookies.UserAgent;

            Client = await CreateClientAsync(new SiteClientOptions { BaseAddress = new Uri(URLInUse + AffiliateCode), Cookies = cookies.Cookies, Headers = cookies.Headers, UserAgent = cookies.UserAgent });
            return true;
        }

        /// <summary>
        /// Opens a new socket with the saved cookies, authenticates it with the saved token and sets up
        /// the balance subscription and server seed. Returns false if the socket could not be opened;
        /// throws <see cref="BchGraphqlException"/> if the server rejects the token.
        /// </summary>
        async Task<bool> ConnectAndAuthenticate()
        {
            if (!await OpenSocket(savedCookies, savedHeaders, savedUserAgent))
                return false;

            var auth = await SendOperation(
                "query Authenticate($authToken: String!) { authenticate(authToken: $authToken) { _id username authToken } }",
                new { authToken });
            var account = auth.GetProperty("authenticate");
            if (account.ValueKind != JsonValueKind.Object)
                throw new BchGraphqlException(JsonSerializer.SerializeToElement("authenticate returned no account"));
            // The server may hand back a refreshed token.
            if (account.TryGetProperty("authToken", out var newToken) && newToken.ValueKind == JsonValueKind.String)
                authToken = newToken.GetString();

            await SubscribeBalance();
            await RefreshServerSeed();
            return true;
        }

        /// <summary>
        /// Starts reconnecting, or joins a reconnect already under way. Resolves to true once the socket
        /// is open and authenticated again.
        /// </summary>
        Task<bool> StartReconnect()
        {
            lock (reconnectLock)
            {
                if (reconnectTask == null || reconnectTask.IsCompleted)
                    reconnectTask = Task.Run(ReconnectAsync);
                return reconnectTask;
            }
        }

        async Task<bool> ReconnectAsync()
        {
            // First reuse the token and cookies from the last login: the socket only needs to be
            // authenticated again.
            for (int attempt = 0; attempt < ReconnectDelays.Length; attempt++)
            {
                await Task.Delay(ReconnectDelays[attempt]);
                if (!isBch)
                    return false;
                try
                {
                    _logger?.LogInformation($"BCHGames: reconnecting socket (attempt {attempt + 1} of {ReconnectDelays.Length})");
                    if (await ConnectAndAuthenticate())
                    {
                        _logger?.LogInformation("BCHGames: socket reconnected");
                        return FinishReconnect();
                    }
                    _logger?.LogWarning("BCHGames: socket reconnect attempt failed to open the socket");
                }
                catch (BchGraphqlException e)
                {
                    // The token is no longer accepted: retrying with it won't help.
                    _logger?.LogWarning($"BCHGames: saved token rejected on reconnect: {e.Message}");
                    break;
                }
                catch (Exception e)
                {
                    _logger?.LogWarning($"BCHGames: socket reconnect attempt failed: {e.Message}");
                }
            }

            // Then get a fresh token and Cloudflare cookies from the browser, as a manual login would.
            if (!isBch)
                return false;
            try
            {
                _logger?.LogInformation("BCHGames: reconnecting through browser login");
                if (await LoadBrowserSession() && await ConnectAndAuthenticate())
                {
                    _logger?.LogInformation("BCHGames: reconnected through browser login");
                    return FinishReconnect();
                }
            }
            catch (Exception e)
            {
                _logger?.LogError($"BCHGames: browser login on reconnect failed: {e}");
            }

            CloseSocket();
            if (isBch)
            {
                isBch = false;
                callLoginFinished(false);
                callError("Connection to bch.games was closed and could not be restored. Please log in again.", true, ErrorType.Unknown);
            }
            return false;
        }

        bool FinishReconnect()
        {
            // The user may have disconnected while the reconnect was running.
            if (!isBch)
            {
                CloseSocket();
                return false;
            }
            return true;
        }

        /// <summary>
        /// Waits for the socket to be usable, reconnecting if it dropped. Returns false if the
        /// connection could not be restored (the fatal error has already been raised then).
        /// </summary>
        async Task<bool> EnsureConnected()
        {
            Task<bool> pendingReconnect;
            lock (reconnectLock)
                pendingReconnect = reconnectTask != null && !reconnectTask.IsCompleted ? reconnectTask : null;
            if (pendingReconnect != null)
                return await pendingReconnect;
            if (Sock?.State == SiteSocketState.Open)
                return true;
            if (!isBch)
                return false;
            return await StartReconnect();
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
            FailAllPending(new BchSocketClosedException());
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
                throw new BchSocketClosedException();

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
            _logger?.LogWarning("BCHGames socket closed");
            pingTimer?.Dispose();
            pingTimer = null;
            connectionAck?.TrySetResult(false);
            FailAllPending(new BchSocketClosedException());
            // Reconnect in the background; bets wait for it in EnsureConnected. If it fails, the
            // reconnect raises the fatal error.
            if (isBch)
                _ = StartReconnect();
        }

        private void Sock_Error(object sender, SiteSocketErrorEventArgs e)
        {
            _logger?.LogError(e.Exception?.ToString());
        }

        #endregion

        #region stats / seeds

        // The site pushes the balance twice for a winning bet (after the stake is taken and after it pays), and
        // often only after the bet's result. Bets therefore add their own profit, and what is pushed
        // is used once no bet has been placed for a moment, to pick up deposits and the like.
        static readonly TimeSpan BalanceSettleTime = TimeSpan.FromSeconds(3);
        readonly object balanceLock = new object();
        decimal? pushedBalance;
        int betsInFlight;
        long betsFinished;

        async Task<T> HoldBalance<T>(Func<Task<T>> placeBet)
        {
            lock (balanceLock)
            {
                betsInFlight++;
                pushedBalance = null;
            }
            try
            {
                return await placeBet();
            }
            finally
            {
                lock (balanceLock)
                {
                    betsInFlight--;
                    betsFinished++;
                }
                // also corrects the balance after a bet whose result never came
                _ = ApplyPushedBalanceOnceQuiet();
            }
        }

        async Task ApplyPushedBalanceOnceQuiet()
        {
            long finished;
            lock (balanceLock)
                finished = betsFinished;
            await Task.Delay(BalanceSettleTime);
            lock (balanceLock)
            {
                if (betsInFlight > 0 || finished != betsFinished)
                    return;
            }
            ApplyPushedBalance();
        }

        void ApplyPushedBalance()
        {
            lock (balanceLock)
            {
                if (pushedBalance is not decimal balance)
                    return;
                Stats.Balance = balance;
                pushedBalance = null;
            }
            callStatsUpdated(Stats);
        }

        async Task SubscribeBalance()
        {
            var firstUpdate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Subscribe("subscription { balance { after before } }", null, data =>
            {
                var bal = data.GetProperty("balance");
                if (bal.TryGetProperty("after", out var after) && after.ValueKind == JsonValueKind.Number)
                {
                    decimal balance = after.GetDecimal() / SatoshisPerBch;
                    bool betting;
                    lock (balanceLock)
                    {
                        pushedBalance = balance;
                        betting = betsInFlight > 0;
                    }
                    if (!firstUpdate.Task.IsCompleted && !betting)
                        ApplyPushedBalance();
                    else
                        _ = ApplyPushedBalanceOnceQuiet();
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
                if (!await EnsureConnected())
                    return null;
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
                callError(e.Message.Contains("CAPTCHA")
                    ? "bch.games wants a captcha before it changes the server seed, so it has to be done on the site."
                    : "Could not rotate seed: " + e.Message, false, ErrorType.ResetSeed);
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

        public Task<DiceBet> PlaceDiceBet(PlaceDiceBet BetDetails) => HoldBalance(() => PlayDice(BetDetails));

        async Task<DiceBet> PlayDice(PlaceDiceBet BetDetails)
        {
            try
            {
                if (!await EnsureConnected())
                    return null;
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
                Stats.Balance += bet.Profit;
                callBetFinished(bet);
                return bet;
            }
            catch (BchSocketClosedException)
            {
                await HandleBetLostToClosedSocket();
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

        /// <summary>
        /// The socket closed while a bet was in flight, so whether the server placed it is unknown.
        /// No error is raised (an Unknown error stops the bot by default); the bot's retry timer
        /// places the bet again once the socket is back, and the balance subscription corrects the
        /// balance if the lost bet did go through.
        /// </summary>
        async Task HandleBetLostToClosedSocket()
        {
            _logger?.LogWarning("BCHGames: socket closed while a bet was in flight; its result is unknown. Waiting for reconnect.");
            await EnsureConnected();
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
        public Task<LimboBet> PlaceLimboBet(PlaceLimboBet BetDetails) => HoldBalance(() => PlayLimbo(BetDetails));

        async Task<LimboBet> PlayLimbo(PlaceLimboBet BetDetails)
        {
            try
            {
                if (!await EnsureConnected())
                    return null;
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
                Stats.Balance += bet.Profit;
                callBetFinished(bet);
                return bet;
            }
            catch (BchSocketClosedException)
            {
                await HandleBetLostToClosedSocket();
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

        // A round at the highest multipliers takes minutes, and betting only opens once the last one is over.
        static readonly TimeSpan CrashTimeout = TimeSpan.FromMinutes(10);
        static readonly TimeSpan CrashPollInterval = TimeSpan.FromSeconds(1);
        const int MaxCrashRoundAttempts = 3;

        const string CrashSubscription =
            "subscription { crash { __typename" +
            " ... on CrashGameEvent_WaitingForFirstBet { round { id } }" +
            " ... on CrashGameEvent_Countdown { round { id } } } }";
        const string CrashMutation =
            "mutation PlayCrash($amount: Float!, $autoCashoutAt: Float!, $crashRoundId: Float!) {" +
            " playCrash(amount: $amount, autoCashoutAt: $autoCashoutAt, crashRoundId: $crashRoundId) { id amount autoCashoutAt } }";
        const string CrashResultQuery =
            "query CrashResult($betId: Float!) { crashWaitForBetFinalization(betId: $betId) { id isWin profit amount autoCashoutAt } }";
        const string CrashRoundQuery =
            "query CrashRound($gameId: Float!) { crashRound(gameId: $gameId) { id done crashPoint } }";

        /// <summary>Waits for a round after <paramref name="after"/> that is taking bets, and returns its id.</summary>
        async Task<decimal> WaitForOpenCrashRound(decimal after)
        {
            var open = new TaskCompletionSource<decimal>(TaskCreationOptions.RunContinuationsAsynchronously);
            string id = Subscribe(CrashSubscription, null, data =>
            {
                if (data.Get("crash") is JsonElement crash
                    && crash.GetText("__typename") is "CrashGameEvent_WaitingForFirstBet" or "CrashGameEvent_Countdown"
                    && crash.Get("round")?.GetNumber("id") is decimal round && round > after)
                    open.TrySetResult(round);
            });
            try
            {
                DateTime deadline = DateTime.UtcNow + CrashTimeout;
                while (await Task.WhenAny(open.Task, Task.Delay(CrashPollInterval)) != open.Task)
                {
                    // subscriptions are dropped along with the socket
                    if (!subscriptions.ContainsKey(id) || Sock?.State != SiteSocketState.Open)
                        throw new BchSocketClosedException();
                    if (DateTime.UtcNow > deadline)
                        throw new TimeoutException("No crash round opened for bets.");
                }
                return await open.Task;
            }
            finally
            {
                if (subscriptions.TryRemove(id, out _))
                    SafeSend(new JsonObject { ["id"] = id, ["type"] = "complete" });
            }
        }

        /// <summary>
        /// Repeats a query about a bet already placed until <paramref name="read"/> finds its answer,
        /// through errors and reconnects.
        /// </summary>
        async Task<T> QueryUntil<T>(string query, object variables, Func<JsonElement, T?> read) where T : struct
        {
            DateTime deadline = DateTime.UtcNow + CrashTimeout;
            while (DateTime.UtcNow < deadline)
            {
                if (!await EnsureConnected())
                    throw new BchSocketClosedException();
                try
                {
                    // crashWaitForBetFinalization only answers once the bet is settled
                    if (read(await SendOperation(query, variables, deadline - DateTime.UtcNow)) is T answer)
                        return answer;
                }
                catch (Exception e) when (e is BchGraphqlException or BchSocketClosedException)
                {
                    _logger?.LogWarning($"BCHGames: could not read a crash bet yet: {e.Message}");
                }
                await Task.Delay(CrashPollInterval);
            }
            throw new TimeoutException("The round did not end in time.");
        }

        /// <summary>Joins the next round that takes bets with an automatic cashout, and waits for it to crash.</summary>
        public Task<CrashBet> PlaceCrashBet(PlaceCrashBet BetDetails) => HoldBalance(() => PlayCrash(BetDetails));

        async Task<CrashBet> PlayCrash(PlaceCrashBet BetDetails)
        {
            bool sent = false;
            try
            {
                if (!await EnsureConnected())
                    return null;
                long satoshis = (long)Math.Round(BetDetails.Amount * SatoshisPerBch, 0, MidpointRounding.AwayFromZero);
                if (satoshis < 1)
                {
                    callError("Bet amount is below 1 satoshi.", false, ErrorType.BetTooLow);
                    return null;
                }
                decimal cashoutAt = Math.Round(BetDetails.Payout, 2, MidpointRounding.AwayFromZero);

                decimal round = 0;
                JsonElement placed;
                for (int attempt = 1; ; attempt++)
                {
                    round = await WaitForOpenCrashRound(round);
                    try
                    {
                        sent = true;
                        placed = (await SendOperation(CrashMutation, new { amount = satoshis, autoCashoutAt = cashoutAt, crashRoundId = round })).GetProperty("playCrash");
                        break;
                    }
                    catch (BchGraphqlException e)
                    {
                        sent = false; // refused, so there is no bet
                        if (attempt >= MaxCrashRoundAttempts || ClassifyError(e.Message) != ErrorType.Unknown)
                            throw;
                        // most likely the round started just before the bet got there
                        _logger?.LogWarning($"BCHGames: crash round {round} refused the bet, trying the next one: {e.Message}");
                    }
                }

                decimal betId = placed.GetProperty("id").GetDecimal();
                var (won, profit) = await QueryUntil<(bool, decimal)>(CrashResultQuery, new { betId }, data =>
                    data.Get("crashWaitForBetFinalization") is JsonElement result && result.GetBool("isWin") is bool isWin && result.GetNumber("profit") is decimal amount
                        ? (isWin, amount / SatoshisPerBch) : null);
                decimal crash = await QueryUntil<decimal>(CrashRoundQuery, new { gameId = round }, data =>
                    data.Get("crashRound") is JsonElement result && result.GetBool("done") == true ? result.GetNumber("crashPoint") : null);

                decimal staked = (placed.GetNumber("amount") ?? satoshis) / SatoshisPerBch;
                var bet = new CrashBet
                {
                    Guid = BetDetails.GUID,
                    BetID = betId.ToString("0", CultureInfo.InvariantCulture),
                    TotalAmount = staked,
                    Amount = staked,
                    Payout = placed.GetNumber("autoCashoutAt") ?? cashoutAt,
                    Crash = crash,
                    Profit = profit,
                    IsWin = won,
                    DateValue = DateTime.Now,
                    Currency = CurrentCurrency,
                    Edge = CrashSettings.Edge
                };
                AddToStats(bet);
                Stats.Balance += bet.Profit;
                callBetFinished(bet);
                return bet;
            }
            catch (BchSocketClosedException) when (!sent)
            {
                await HandleBetLostToClosedSocket();
            }
            catch (BchGraphqlException e) when (!sent)
            {
                _logger?.LogWarning($"BCHGames crash bet rejected: {e.Errors}");
                callError(e.Message, false, ClassifyError(e.Message));
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                if (sent)
                    callResultUnknown(Games.Crash, e.Message);
                else
                    callError("Bet failed: " + e.Message, false, ErrorType.Unknown);
            }
            return null;
        }

        const string HiLoDetails = " details { __typename ... on HiloGameDetails { cards picks } }";
        const string HiLoFinishedFields = " id isWin profit amount multiplier" + HiLoDetails + " provablyFair { clientSeed nonce serverSeed { hash } }";
        const string HiLoStartMutation =
            "mutation PlayHilo($amount: Float!, $card: String!, $clientSeed: String!) {" +
            " playHilo(amount: $amount, card: $card, clientSeed: $clientSeed) { _id amount" + HiLoDetails + " } }";
        const string HiLoPickMutation =
            "mutation HiloPick($id: ID!, $pick: HiloGamePick!) { hiloPick(_id: $id, pick: $pick) { __typename" +
            " ... on SinglePlayerGameBet {" + HiLoFinishedFields + " }" +
            " ... on SinglePlayerGameBetInProgress { _id" + HiLoDetails + " } } }";
        const string HiLoCashoutMutation =
            "mutation HiloCashout($id: ID!) { hiloCashout(_id: $id) {" + HiLoFinishedFields + " } }";

        /// <summary>
        /// Plays one round: start from the card that gives the chosen chance, guess once, and cash out if
        /// the guess was right.
        /// </summary>
        public Task<HiLoBet> PlaceHiLoBet(PlaceHiLoBet BetDetails) => HoldBalance(() => PlayHiLo(BetDetails));

        async Task<HiLoBet> PlayHiLo(PlaceHiLoBet BetDetails)
        {
            bool sent = false;
            try
            {
                if (!await EnsureConnected())
                    return null;
                string seed = clientSeed ??= GenerateNewClientSeed();
                long satoshis = (long)Math.Round(BetDetails.Amount * SatoshisPerBch, 0, MidpointRounding.AwayFromZero);
                if (satoshis < 1)
                {
                    callError("Bet amount is below 1 satoshi.", false, ErrorType.BetTooLow);
                    return null;
                }
                int card = HiLoCards.StartCard(BetDetails.WinningRanks, BetDetails.High, HiLoSettings.EqualLoses);

                JsonElement started;
                try
                {
                    sent = true;
                    started = (await SendOperation(HiLoStartMutation, new { amount = satoshis, card = "♠" + HiLoCards.Name(card), clientSeed = seed })).GetProperty("playHilo");
                }
                catch (BchGraphqlException)
                {
                    sent = false; // refused, so there is no bet
                    throw;
                }

                // From an ace or king the site itself turns these into "same", "higher" or "lower".
                string id = started.GetText("_id");
                JsonElement finished = (await SendOperation(HiLoPickMutation, new { id, pick = BetDetails.High ? "HigherOrSame" : "LowerOrSame" })).GetProperty("hiloPick");
                if (finished.GetText("__typename") == "SinglePlayerGameBetInProgress")
                {
                    finished = (await WithRetries(async () =>
                    {
                        if (!await EnsureConnected())
                            throw new BchSocketClosedException();
                        return await SendOperation(HiLoCashoutMutation, new { id });
                    })).GetProperty("hiloCashout");
                }

                // cards are written as suit and rank, starting with the card guessed from
                JsonElement? cards = finished.Get("details")?.Get("cards");
                int result = cards is JsonElement { ValueKind: JsonValueKind.Array } dealt && dealt.GetArrayLength() > 1 ? HiLoCards.Rank(dealt[1].GetString()?.Substring(1)) : 0;
                if (result == 0)
                    throw new InvalidOperationException("The site did not say which card was drawn.");
                JsonElement? fair = finished.Get("provablyFair");
                var bet = new HiLoBet
                {
                    Guid = BetDetails.GUID,
                    BetID = finished.GetProperty("id").GetDecimal().ToString("0", CultureInfo.InvariantCulture),
                    TotalAmount = finished.GetProperty("amount").GetDecimal() / SatoshisPerBch,
                    Profit = finished.GetProperty("profit").GetDecimal() / SatoshisPerBch,
                    IsWin = finished.GetProperty("isWin").GetBoolean(),
                    High = BetDetails.High,
                    Chance = HiLoCards.Chance(BetDetails.WinningRanks),
                    Card = card,
                    Result = result,
                    DateValue = DateTime.Now,
                    Currency = CurrentCurrency,
                    Edge = HiLoSettings.Edge,
                    ClientSeed = fair?.GetText("clientSeed"),
                    Nonce = (long)(fair?.GetNumber("nonce") ?? 0),
                    ServerHash = fair?.Get("serverSeed")?.GetText("hash")
                };
                serverHash = bet.ServerHash ?? serverHash;
                AddToStats(bet);
                Stats.Balance += bet.Profit;
                callBetFinished(bet);
                return bet;
            }
            catch (BchGraphqlException e) when (!sent)
            {
                _logger?.LogWarning($"BCHGames HiLo bet rejected: {e.Errors}");
                callError(e.Message, false, ClassifyError(e.Message));
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                if (sent)
                    callResultUnknown(Games.HiLo, e.Message);
                else
                    callError("Bet failed: " + e.Message, false, ErrorType.Unknown);
            }
            return null;
        }

        #endregion
    }

    /// <summary>The bch.games socket closed (or was not open) before an operation got its result.</summary>
    public class BchSocketClosedException : Exception
    {
        public BchSocketClosedException() : base("BCHGames socket closed") { }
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
