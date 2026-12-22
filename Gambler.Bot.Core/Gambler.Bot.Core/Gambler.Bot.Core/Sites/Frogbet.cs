using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.HiLo;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Helpers;
using Gambler.Bot.Core.SiteClient;
using Gambler.Bot.Core.Sites.Classes;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Gambler.Bot.Core.Sites
{
    /// <summary>
    /// Frogbet (frogbet.com). Login is email + emailed code only, so the site supports browser
    /// login only. The front-end talks to https://api.frogbet.com:
    /// <list type="bullet">
    /// <item>POST /api/v1/auth/refresh — uses the HttpOnly <c>refresh_token</c> cookie (path
    /// /api/v1/auth) and returns a 15 minute bearer access token plus a streaming token.</item>
    /// <item>POST /api/v1/originals/play — places dice/limbo bets with the bearer token.</item>
    /// <item>POST /api/v1/originals/hilo/start, .../hilo/{round}/action and .../hilo/{round}/cashout — play a high/low round.</item>
    /// <item>GET /api/v1/user/events?token={streaming token} — server-sent events; the first
    /// <c>wallets</c> event carries the balances.</item>
    /// </list>
    /// </summary>
    public class Frogbet : BaseSite, iDice, iLimbo, iHiLo
    {
        const string ApiBase = "https://api.frogbet.com";
        const string RefreshPath = "/api/v1/auth/refresh";
        const string PlayPath = "/api/v1/originals/play";
        const string HiLoPath = "/api/v1/originals/hilo/";
        const string EventsPath = "/api/v1/user/events";
        const string SwitchWalletPath = "/api/v1/user/wallet/switch";

        static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

        private string accessToken = "";
        private string streamingToken = "";
        private string refreshToken = "";
        private DateTime accessTokenExpires = DateTime.MinValue;
        private string fallbackAuthorization = null;
        private string userAgent = null;
        private string visitorId = null;
        private string siteOrigin = "https://frogbet.com";
        private string activeWalletCurrency = null;
        private readonly SemaphoreSlim refreshLock = new SemaphoreSlim(1, 1);
        private HttpClient eventsClient;

        public DiceConfig DiceSettings { get; set; }
        public LimboConfig LimboSettings { get; set; }
        public HiLoConfig HiLoSettings { get; set; }

        public Frogbet(ILogger logger) : base(logger)
        {
            StaticLoginParams = new LoginParameter[] { };

            SiteURL = "https://frogbet.com/?ref=vhg1fzfa";
            SiteName = "Frogbet";
            SiteAbbreviation = "FB";
            this.Mirrors.Add("https://frogbet.com");
            AffiliateCode = "?ref=vhg1fzfa";

            this.Stats = new SiteStats();
            this.TipUsingName = false;
            this.AutoInvest = false;
            this.AutoWithdraw = false;
            this.CanChangeSeed = false;
            this.CanChat = false;
            this.CanGetSeed = false;
            this.CanRegister = false;
            this.CanSetClientSeed = false;
            this.CanTip = false;
            this.CanVerify = false;
            // The site's own currency list. Bets are placed from the active wallet, which is
            // switched to the bot's selected currency with /user/wallet/switch.
            this.Currencies = new string[] { "USDT", "USDC", "BTC", "ETH", "SOL", "LTC", "DOGE", "TRX", "BNB", "XRP", "ZEC", "SUI" };
            SupportedGames = new Games[] { Games.Dice, Games.Limbo, Games.HiLo };
            CurrentCurrency = "USDT";
            this.DiceBetURL = "https://frogbet.com/originals/dice/{0}";
            SupportsNormalLogin = false;
            SupportsBrowserLogin = true;
            NeedsBrowserBypass = true;
            // Rolls are 0.00 - 100.00; "over X" wins when roll > X, "under X" when roll < X.
            DiceSettings = new DiceConfig() { Edge = 1, MaxRoll = 100m };
            LimboSettings = new LimboConfig() { Edge = 1, MaxPayout = 1000000 };
            // "Higher" and "lower" are strict here: the same rank loses both.
            HiLoSettings = new HiLoConfig() { Edge = 1, EqualLoses = true };
            NonceBased = false;
            IsEnabled = true;
        }

        public override void SetProxy(ProxyDetails ProxyInfo)
        {
            // Proxies are not supported by the site clients yet.
        }

        protected override void _Disconnect()
        {
            accessToken = "";
            streamingToken = "";
            refreshToken = "";
            fallbackAuthorization = null;
            accessTokenExpires = DateTime.MinValue;
            activeWalletCurrency = null;
            eventsClient?.Dispose();
            eventsClient = null;
            LoggedIn = false;
        }

        protected override Task<bool> _Login(LoginParamValue[] LoginParams)
        {
            // Frogbet only supports email + emailed code, which needs the browser login.
            callLoginFinished(false);
            return Task.FromResult(false);
        }

        protected override async Task<bool> _BrowserLogin()
        {
            try
            {
                siteOrigin = (URLInUse ?? "https://frogbet.com").TrimEnd('/');

                // Wait for the user to log in (email + code). The refresh_token cookie is set by
                // api.frogbet.com once the login completes. Headers of the front-end's API calls
                // are captured too, so the page's bearer token can be used as a fallback.
                var config = await CallBypassRequired(siteOrigin + "/" + AffiliateCode, ["refresh_token"], false, "api.frogbet.com/api/v1", null, true);
                if (config == null)
                {
                    callLoginFinished(false);
                    return false;
                }

                userAgent = config.UserAgent;
                refreshToken = FindCookie(config.Cookies, "refresh_token");
                if (config.Headers != null)
                {
                    foreach (var header in config.Headers)
                    {
                        if (header.Key.Equals("authorization", StringComparison.OrdinalIgnoreCase) && header.Value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                            fallbackAuthorization = header.Value.Substring(7).Trim();
                        else if (header.Key.Equals("x-fp-visitor-id", StringComparison.OrdinalIgnoreCase))
                            visitorId = header.Value;
                    }
                }

                var headers = new Dictionary<string, string>
                {
                    { "Accept", "application/json" },
                    { "Origin", siteOrigin },
                    { "Referer", siteOrigin + "/" }
                };
                if (!string.IsNullOrWhiteSpace(visitorId))
                    headers["X-Fp-Visitor-Id"] = visitorId;

                Client = await CreateClientAsync(new SiteClientOptions
                {
                    BaseAddress = new Uri(siteOrigin),
                    Cookies = config.Cookies ?? new CookieContainer(),
                    UserAgent = config.UserAgent,
                    Headers = headers
                });

                if (!await RefreshAccessToken())
                {
                    if (string.IsNullOrWhiteSpace(fallbackAuthorization))
                    {
                        _logger?.LogError("Frogbet: could not get an access token. Make sure you are logged in on the site before pressing Done.");
                        callLoginFinished(false);
                        return false;
                    }
                    // The page's own token is valid for up to 15 minutes; later refreshes may still work.
                    accessToken = fallbackAuthorization;
                    accessTokenExpires = DateTime.UtcNow.AddMinutes(10);
                }

                LoggedIn = true;
                await _UpdateStats();
                callLoginFinished(true);
                return true;
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                callLoginFinished(false);
                return false;
            }
        }

        static string FindCookie(CookieContainer container, string name)
        {
            if (container == null)
                return null;
            return container.GetAllCookies()
                .Where(x => x.Name == name && !x.Expired)
                .Select(x => x.Value)
                .LastOrDefault();
        }

        /// <summary>Gets a new access token using the refresh_token cookie. Returns false if it failed.</summary>
        async Task<bool> RefreshAccessToken()
        {
            await refreshLock.WaitAsync();
            try
            {
                var body = JsonSerializer.Serialize(new { refresh_token = string.IsNullOrWhiteSpace(refreshToken) ? accessToken : refreshToken });
                var request = new HttpRequestMessage(HttpMethod.Post, ApiBase + RefreshPath)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                };
                string bearer = string.IsNullOrWhiteSpace(accessToken) ? fallbackAuthorization : accessToken;
                if (!string.IsNullOrWhiteSpace(bearer))
                    request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bearer);

                var response = await Client.SendAsync(request);
                var content = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    _logger?.LogError($"Frogbet: token refresh failed ({(int)response.StatusCode}): {content}");
                    return false;
                }
                var auth = JsonSerializer.Deserialize<AuthResponse>(content, JsonOptions);
                if (string.IsNullOrWhiteSpace(auth?.access_token))
                    return false;

                accessToken = auth.access_token;
                streamingToken = auth.streaming_token;
                accessTokenExpires = DateTime.UtcNow.AddSeconds(auth.expires_in > 0 ? auth.expires_in : 900);
                if (!string.IsNullOrWhiteSpace(auth.refresh_token))
                    refreshToken = auth.refresh_token;

                // The refresh token is rotated through Set-Cookie; keep our copy in step.
                try
                {
                    var cookies = await Client.GetCookiesAsync(new Uri(ApiBase + RefreshPath));
                    var rotated = cookies?.GetCookies(new Uri(ApiBase + RefreshPath))["refresh_token"]?.Value;
                    if (!string.IsNullOrWhiteSpace(rotated))
                        refreshToken = rotated;
                }
                catch
                {
                }
                return true;
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                return false;
            }
            finally
            {
                refreshLock.Release();
            }
        }

        async Task EnsureAccessToken()
        {
            if (string.IsNullOrWhiteSpace(accessToken) || DateTime.UtcNow > accessTokenExpires.AddSeconds(-60))
                await RefreshAccessToken();
        }

        /// <summary>POSTs json to the API with the bearer token, refreshing and retrying once on 401.</summary>
        async Task<(HttpResponseMessage Response, string Content)> PostApi(string path, object payload)
        {
            await EnsureAccessToken();
            string body = JsonSerializer.Serialize(payload);
            for (int attempt = 0; ; attempt++)
            {
                var request = new HttpRequestMessage(HttpMethod.Post, ApiBase + path)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                };
                request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + accessToken);
                var response = await Client.SendAsync(request);
                var content = await response.Content.ReadAsStringAsync();
                if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0 && await RefreshAccessToken())
                    continue;
                return (response, content);
            }
        }

        protected override async Task<SiteStats> _UpdateStats()
        {
            try
            {
                await EnsureAccessToken();
                if (string.IsNullOrWhiteSpace(streamingToken))
                {
                    _logger?.LogWarning("Frogbet: no streaming token (the token refresh has not succeeded), so the balance cannot be loaded.");
                    return Stats;
                }

                var wallets = await ReadWallets();
                var active = wallets?.wallets?.FirstOrDefault(x => x.is_active);
                if (active != null)
                    activeWalletCurrency = active.currency;

                // The bot's selected currency decides which wallet the site bets from.
                await EnsureActiveWallet();

                var wallet = wallets?.wallets?
                    .Where(x => string.Equals(x.currency, CurrentCurrency, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(x => x.wallet_type == "main")
                    .FirstOrDefault();
                Stats.Balance = wallet == null ? 0 : WalletBalance(wallet);

                return Stats;
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                return null;
            }
        }

        static decimal WalletBalance(Wallet wallet)
            => decimal.TryParse(wallet?.balance, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal balance) ? balance : 0;

        /// <summary>
        /// Makes the site's active wallet match the bot's selected currency. Bets have no currency
        /// field, so the site always bets from the active wallet. Returns false if it could not switch.
        /// </summary>
        async Task<bool> EnsureActiveWallet()
        {
            if (string.IsNullOrWhiteSpace(CurrentCurrency))
                return false;
            if (string.Equals(activeWalletCurrency, CurrentCurrency, StringComparison.OrdinalIgnoreCase))
                return true;

            var (response, content) = await PostApi(SwitchWalletPath, new { currency = CurrentCurrency });
            SwitchWalletResponse result = null;
            try
            {
                result = JsonSerializer.Deserialize<SwitchWalletResponse>(content, JsonOptions);
            }
            catch
            {
            }
            if (response.IsSuccessStatusCode && result?.success == true)
            {
                activeWalletCurrency = result.active_wallet?.currency ?? CurrentCurrency;
                return true;
            }

            string message = ExtractError(content) ?? $"({(int)response.StatusCode})";
            _logger?.LogError($"Frogbet: could not switch to the {CurrentCurrency} wallet: {content}");
            callError($"Could not switch Frogbet to the {CurrentCurrency} wallet: {message}", false, ErrorType.Other);
            return false;
        }

        /// <summary>
        /// Opens the user event stream and returns the first "wallets" event (the server sends one
        /// immediately after connecting). The stream is read directly rather than through the site
        /// client, because the browser transport cannot stream responses.
        /// </summary>
        async Task<WalletsEvent> ReadWallets()
        {
            if (eventsClient == null)
            {
                eventsClient = new HttpClient(new SocketsHttpHandler
                {
                    AutomaticDecompression = DecompressionMethods.All
                })
                { Timeout = Timeout.InfiniteTimeSpan };
                if (!string.IsNullOrWhiteSpace(userAgent))
                    eventsClient.DefaultRequestHeaders.UserAgent.TryParseAdd(userAgent);
            }

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var request = new HttpRequestMessage(HttpMethod.Get, $"{ApiBase}{EventsPath}?token={Uri.EscapeDataString(streamingToken)}");
            request.Headers.TryAddWithoutValidation("Accept", "text/event-stream");
            request.Headers.TryAddWithoutValidation("Cache-Control", "no-cache");
            request.Headers.TryAddWithoutValidation("Origin", siteOrigin);
            request.Headers.TryAddWithoutValidation("Referer", siteOrigin + "/");

            using var response = await eventsClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                _logger?.LogError($"Frogbet: could not open user events ({(int)response.StatusCode}).");
                return null;
            }
            using var stream = await response.Content.ReadAsStreamAsync(cts.Token);
            using var reader = new StreamReader(stream);

            string eventName = null;
            var data = new StringBuilder();
            while (!cts.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(cts.Token);
                if (line == null)
                    break;
                if (line.Length == 0)
                {
                    // End of an event.
                    if (eventName == "wallets" && data.Length > 0)
                        return JsonSerializer.Deserialize<WalletsEvent>(data.ToString(), JsonOptions);
                    eventName = null;
                    data.Clear();
                }
                else if (line.StartsWith("event:"))
                    eventName = line.Substring(6).Trim();
                else if (line.StartsWith("data:"))
                {
                    if (data.Length > 0)
                        data.Append('\n');
                    data.Append(line.Substring(5).TrimStart());
                }
            }
            return null;
        }

        public async Task<DiceBet> PlaceDiceBet(PlaceDiceBet BetDetails)
        {
            try
            {
                if (!await EnsureActiveWallet())
                    return null;
                decimal target = Math.Round(BetDetails.High ? DiceSettings.MaxRoll - BetDetails.Chance : BetDetails.Chance, 2);
                var payload = new
                {
                    game_type = "dice",
                    game_params = new { target = target, condition = BetDetails.High ? "over" : "under" },
                    bet_amount = FormatAmount(BetDetails.Amount)
                };
                var (response, content) = await PostApi(PlayPath, payload);
                var result = ParsePlay(response, content, BetDetails.Amount);
                if (result == null)
                    return null;

                var bet = new DiceBet
                {
                    BetID = result.round_id,
                    TotalAmount = ParseDecimal(result.bet_amount, BetDetails.Amount),
                    Chance = BetDetails.High ? DiceSettings.MaxRoll - target : target,
                    High = BetDetails.High,
                    Roll = result.result?.roll ?? 0,
                    Profit = ParseDecimal(result.profit, 0),
                    DateValue = DateTime.Now,
                    Currency = CurrentCurrency,
                    Guid = BetDetails.GUID
                };
                ApplyBetToStats(bet.TotalAmount, bet.Profit, result.result?.won ?? bet.Profit > 0);
                callBetFinished(bet);
                return bet;
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                callError(e.Message, false, ErrorType.Unknown);
                return null;
            }
        }

        public async Task<LimboBet> PlaceLimboBet(PlaceLimboBet BetDetails)
        {
            try
            {
                if (!await EnsureActiveWallet())
                    return null;
                var payload = new
                {
                    game_type = "limbo",
                    game_params = new { target_multiplier = Math.Round(BetDetails.Payout, 2) },
                    bet_amount = FormatAmount(BetDetails.Amount)
                };
                var (response, content) = await PostApi(PlayPath, payload);
                var result = ParsePlay(response, content, BetDetails.Amount);
                if (result == null)
                    return null;

                var bet = new LimboBet
                {
                    BetID = result.round_id,
                    TotalAmount = ParseDecimal(result.bet_amount, BetDetails.Amount),
                    Payout = result.result?.target_multiplier ?? Math.Round(BetDetails.Payout, 2),
                    Result = result.result?.multiplier ?? 0,
                    Profit = ParseDecimal(result.profit, 0),
                    DateValue = DateTime.Now,
                    Currency = CurrentCurrency,
                    Guid = BetDetails.GUID
                };
                ApplyBetToStats(bet.TotalAmount, bet.Profit, result.result?.won ?? bet.Profit > 0);
                callBetFinished(bet);
                return bet;
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                callError(e.Message, false, ErrorType.Unknown);
                return null;
            }
        }

        // A round allows 51 actions, so after this many skips a guess has to be made.
        const int MaxHiLoSkips = 49;
        // Skipping until the exact card turns up takes 13 cards on average. After this many, the mirror
        // card guessed the other way, which has the same chance and payout, will do as well.
        const int HiLoSkipsBeforeMirror = 20;

        /// <summary>
        /// Whether to guess from this card, and which way. The site deals the first card, so the bot skips
        /// (which is free) until one gives the chance the bet asked for.
        /// </summary>
        /// <returns>True for high, false for low, or null to skip the card.</returns>
        static bool? ChooseHiLoGuess(int card, PlaceHiLoBet bet, int skips)
        {
            int Off(bool high)
            {
                int ranks = HiLoCards.WinningRanks(card, high, true);
                return ranks < 1 ? int.MaxValue : Math.Abs(ranks - bet.WinningRanks);
            }
            if (Off(bet.High) == 0)
                return bet.High;
            if (skips >= HiLoSkipsBeforeMirror && Off(!bet.High) == 0)
                return !bet.High;
            if (skips < MaxHiLoSkips)
                return null;
            return Off(bet.High) <= Off(!bet.High) ? bet.High : !bet.High;
        }

        async Task<JsonElement> PostHiLo(string path, object payload)
        {
            var (response, content) = await PostApi(HiLoPath + path, payload);
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException(ExtractError(content) ?? $"The site refused the request ({(int)response.StatusCode}).");
            using var document = JsonDocument.Parse(content);
            return document.RootElement.Clone();
        }

        static int ReadCard(JsonElement json, string name)
        {
            int card = (int)(json.Get(name)?.GetNumber("value") ?? 0);
            return card >= 1 && card <= HiLoCards.Ranks ? card : throw new InvalidOperationException("The site did not say which card was dealt.");
        }

        /// <summary>
        /// Plays one round: skip to a card that gives the chosen chance, guess once, and cash out if the
        /// guess was right.
        /// </summary>
        public async Task<HiLoBet> PlaceHiLoBet(PlaceHiLoBet BetDetails)
        {
            try
            {
                if (!await EnsureActiveWallet())
                    return null;
                var (response, content) = await PostApi(HiLoPath + "start", new { bet_amount = FormatAmount(BetDetails.Amount) });
                string roundId = ParsePlay(response, content, BetDetails.Amount)?.round_id;
                if (roundId == null)
                    return null;

                using var document = JsonDocument.Parse(content);
                decimal amount = document.RootElement.GetNumber("bet_amount") ?? BetDetails.Amount;
                int card = ReadCard(document.RootElement, "starting_card");
                bool? guess;
                for (int skips = 0; (guess = ChooseHiLoGuess(card, BetDetails, skips)) == null; skips++)
                    card = ReadCard(await PostHiLo(roundId + "/action", new { action = "skip" }), "next_card");
                bool high = guess.Value;

                JsonElement guessed = await PostHiLo(roundId + "/action", new { action = high ? "higher" : "lower" });
                int result = ReadCard(guessed, "next_card");
                bool won = guessed.GetBool("correct") ?? HiLoCards.Wins(card, result, high, HiLoSettings.EqualLoses);
                decimal profit = -amount;
                if (won)
                {
                    JsonElement paid = await WithRetries(() => PostHiLo(roundId + "/cashout", new { }));
                    decimal? multiplier = paid.GetNumber("payout_multiplier") ?? guessed.GetNumber("multiplier");
                    profit = multiplier * amount - amount ?? paid.GetNumber("profit") ?? throw new InvalidOperationException("The site did not say what the bet won.");
                }

                var bet = new HiLoBet
                {
                    BetID = roundId,
                    Guid = BetDetails.GUID,
                    TotalAmount = amount,
                    Profit = profit,
                    High = high,
                    Chance = HiLoCards.Chance(HiLoCards.WinningRanks(card, high, HiLoSettings.EqualLoses)),
                    Card = card,
                    Result = result,
                    IsWin = won,
                    DateValue = DateTime.Now,
                    Currency = CurrentCurrency,
                    Edge = HiLoSettings.Edge
                };
                ApplyBetToStats(bet.TotalAmount, bet.Profit, won);
                callBetFinished(bet);
                return bet;
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                callResultUnknown(Games.HiLo, e.Message);
                return null;
            }
        }

        /// <summary>Parses a play response, raising a bot error for a failed bet.</summary>
        PlayResponse ParsePlay(HttpResponseMessage response, string content, decimal amount)
        {
            PlayResponse result = null;
            if (response.IsSuccessStatusCode)
            {
                try
                {
                    result = JsonSerializer.Deserialize<PlayResponse>(content, JsonOptions);
                }
                catch
                {
                }
            }
            if (result?.round_id != null)
                return result;

            string message = ExtractError(content) ?? $"Bet failed ({(int)response.StatusCode}).";
            ErrorType type = ErrorType.Unknown;
            bool badBet = false;
            if (ReadIssues(message) is var (issues, badSettings))
            {
                message = issues;
                badBet = badSettings;
            }
            string lower = message.ToLowerInvariant();
            if (badBet)
                type = ErrorType.InvalidBet;
            else if (lower.Contains("balance") || lower.Contains("insufficient") || lower.Contains("funds"))
                type = ErrorType.BalanceTooLow;
            else if (lower.Contains("minimum") || lower.Contains("too low") || lower.Contains("too small") || lower.Contains("must be at least"))
                type = ErrorType.BetTooLow;
            else if (lower == "bad request" && amount > Stats.Balance)
            {
                // all the site says about a bet it cannot cover
                type = ErrorType.BalanceTooLow;
                message = "The bet is more than your balance.";
            }
            else if ((int)response.StatusCode == 400 || (int)response.StatusCode == 422)
                type = ErrorType.InvalidBet;
            _logger?.LogError($"Frogbet bet failed ({(int)response.StatusCode}): {content}");
            callError(message, false, type);
            return null;
        }

        /// <summary>
        /// Reads the list of problems the site finds with a bet, which it sends as json inside its message.
        /// BadSettings is true if any of them is about the bet's settings, such as its odds, rather than its amount.
        /// Null if the message is not such a list.
        /// </summary>
        static (string Message, bool BadSettings)? ReadIssues(string message)
        {
            if (!message.TrimStart().StartsWith("["))
                return null;
            try
            {
                using var document = JsonDocument.Parse(message);
                var issues = document.RootElement.EnumerateArray().ToList();
                var texts = issues.Select(issue => issue.GetText("message")).Where(text => !string.IsNullOrEmpty(text)).Distinct().ToList();
                if (texts.Count == 0)
                    return null;
                bool badSettings = issues.Any(issue => issue.Get("path") is JsonElement { ValueKind: JsonValueKind.Array } path
                    && path.EnumerateArray().Any(part => part.ToString() == "game_params"));
                return (string.Join(". ", texts), badSettings);
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException)
            {
                return null;
            }
        }

        static string ExtractError(string content)
        {
            if (string.IsNullOrWhiteSpace(content))
                return null;
            try
            {
                using var doc = JsonDocument.Parse(content);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    return content;
                foreach (var name in new[] { "message", "error", "detail", "error_description" })
                {
                    if (!root.TryGetProperty(name, out var value))
                        continue;
                    if (value.ValueKind == JsonValueKind.String)
                        return value.GetString();
                    if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("message", out var inner) && inner.ValueKind == JsonValueKind.String)
                        return inner.GetString();
                    if (value.ValueKind == JsonValueKind.Array)
                        return string.Join("; ", value.EnumerateArray().Select(x => x.ToString()));
                }
                return content;
            }
            catch
            {
                return content;
            }
        }

        void ApplyBetToStats(decimal amount, decimal profit, bool won)
        {
            Stats.Bets++;
            if (won)
                Stats.Wins++;
            else
                Stats.Losses++;
            Stats.Wagered += amount;
            Stats.Profit += profit;
            Stats.Balance += profit;
        }

        static string FormatAmount(decimal amount)
            => amount.ToString("0.00######", CultureInfo.InvariantCulture);

        static decimal ParseDecimal(string value, decimal fallback)
            => decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal result) ? result : fallback;

        protected override IGameResult _GetLucky(string ServerSeed, string ClientSeed, int Nonce, Games Game)
        {
            throw new NotImplementedException();
        }

        // JSON models

        private class AuthResponse
        {
            public string access_token { get; set; }
            public string refresh_token { get; set; }
            public string streaming_token { get; set; }
            public int expires_in { get; set; }
            public AuthUser user { get; set; }
        }

        private class AuthUser
        {
            public string id { get; set; }
            public string email { get; set; }
            public string username { get; set; }
        }

        private class PlayResponse
        {
            public string round_id { get; set; }
            public string game_type { get; set; }
            public PlayResult result { get; set; }
            public string bet_amount { get; set; }
            public string payout_multiplier { get; set; }
            public string payout_amount { get; set; }
            public string profit { get; set; }
            public string currency { get; set; }
        }

        private class PlayResult
        {
            // dice
            public decimal? roll { get; set; }
            public decimal? target { get; set; }
            public string condition { get; set; }
            // limbo
            public decimal? multiplier { get; set; }
            public decimal? target_multiplier { get; set; }

            public bool? won { get; set; }
        }

        private class WalletsEvent
        {
            public List<Wallet> wallets { get; set; }
        }

        private class Wallet
        {
            public string currency { get; set; }
            public string balance { get; set; }
            public string wallet_type { get; set; }
            public string usd_balance { get; set; }
            public bool is_active { get; set; }
        }

        private class SwitchWalletResponse
        {
            public bool success { get; set; }
            public Wallet active_wallet { get; set; }
        }
    }
}
