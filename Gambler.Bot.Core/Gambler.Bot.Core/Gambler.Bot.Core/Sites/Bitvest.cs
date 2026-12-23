using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection.Metadata;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Helpers;
using Gambler.Bot.Core.Sites.Classes;
using Gambler.Bot.Core.SiteClient;
using Microsoft.Extensions.Logging;
using static System.Net.WebRequestMethods;

namespace Gambler.Bot.Core.Sites
{
    public class Bitvest : BaseSite, iDice
    {
        public bool isbv = false;
        string accesstoken = "";
        DateTime lastupdate = new DateTime();
        int retrycount = 0;
        DateTime Lastbet = DateTime.Now;
        string secret = "";
        //bitvestCurWeight Weights = null;
        double[] Limits = new double[0];
        string pw = "";
        string lasthash = "";
        Dictionary<string, string> CurrencyMap = new Dictionary<string, string>();
        string seed = "";

        public DiceConfig DiceSettings { get; set; }

        public Bitvest(ILogger logger) : base(logger)
        {
            StaticLoginParams = new LoginParameter[] { new LoginParameter("Username", false, true, false, false), new LoginParameter("Password", true, true, false, true), new LoginParameter("2FA Code", false, false, true, true, true) };
            //this.MaxRoll = 99.99m;
            this.SiteAbbreviation = "BV";
            this.SiteName = "Bitvest";
            this.SiteURL = "https://bitvest.io?r=46534";
            this.Mirrors.Add("https://bitvest.io");
            AffiliateCode = "?r=46534";
            this.Stats = new SiteStats();
            this.TipUsingName = true;
            this.AutoInvest = false;
            this.AutoWithdraw = true;
            this.CanChangeSeed = true;
            this.CanChat = false;
            this.CanGetSeed = true;
            this.CanRegister = false;
            this.CanSetClientSeed = true;
            this.CanTip = true;
            this.CanVerify = true;
            this.Currencies = new string[] { "btc", "tok", "ltc", "eth", "doge", "bch" };
            CurrencyMap.Add("btc", "bitcoins");
            CurrencyMap.Add("tok", "tokens");
            CurrencyMap.Add("ltc", "litecoins");
            CurrencyMap.Add("eth", "ethers");
            CurrencyMap.Add("doge", "dogecoins");
            CurrencyMap.Add("bch", "bcash");
            SupportedGames = new Games[] { Games.Dice };
            CurrentCurrency = "btc";
            this.DiceBetURL = "https://bitvest.io/bet/{0}";
            //this.Edge = 1;
            DiceSettings = new DiceConfig() { Edge = 1, MaxRoll = 99.99m };
            NonceBased = true;
        }


        public override void SetProxy(ProxyDetails ProxyInfo)
        {
            throw new NotImplementedException();
        }

        protected override void _Disconnect()
        {
            isbv = false;
        }

        protected override async Task<bool> _Login(LoginParamValue[] LoginParams)
        {
            //ServicePointManager.SecurityProtocol &= SecurityProtocolType.Ssl3;
            // Bitvest rejects requests without a same-site Origin/Referer with
            // "Invalid login origin or CSRF token. Reload and try again."
            string origin = new Uri(URLInUse).GetLeftPart(UriPartial.Authority);
            Client = await CreateClientAsync(new SiteClientOptions
            {
                BaseAddress = new Uri(URLInUse),
                Headers = new Dictionary<string, string>
                {
                    { "Origin", origin },
                    { "Referer", origin + "/" },
                    { "X-Requested-With", "XMLHttpRequest" }
                }
            });

            string Username = "";
            string Password = "";
            string otp = "";
            foreach (LoginParamValue x in LoginParams)
            {
                if (x.Param.Name.ToLower() == "username")
                    Username = x.Value;
                if (x.Param.Name.ToLower() == "password")
                    Password = x.Value;
                if (x.Param.Name.ToLower() == "2fa code")
                    otp = x.Value;
            }

            try
            {
                string resp = "";// Client.GetStringAsync("").Result;
                List<KeyValuePair<string, string>> pairs = new List<KeyValuePair<string, string>>();
                pairs.Add(new KeyValuePair<string, string>("type", "secret"));
                FormUrlEncodedContent Content = new FormUrlEncodedContent(pairs);
                var response = await Client.PostAsync($"{URLInUse}/login.php", Content);
                resp = await response.Content.ReadAsStringAsync();
                bitvestLoginBase tmpblogin = Parse<bitvestLoginBase>(resp);
                bitvestLogin tmplogin = tmpblogin.data;
                secret = tmpblogin.account.secret;
                pairs = new List<KeyValuePair<string, string>>();
                pairs.Add(new KeyValuePair<string, string>("c", "99999999"));
                pairs.Add(new KeyValuePair<string, string>("g[]", "999999999"));
                pairs.Add(new KeyValuePair<string, string>("k", "0"));
                pairs.Add(new KeyValuePair<string, string>("m", "99999899"));
                pairs.Add(new KeyValuePair<string, string>("u", "0"));
                //pairs.Add(new KeyValuePair<string, string>("self_only", "1"));
                Content = new FormUrlEncodedContent(pairs);
                response = await Client.PostAsync($"{URLInUse}/update.php", Content);
                resp = await response.Content.ReadAsStringAsync();

                string tmpresp = resp;
                tmpblogin = Parse<bitvestLoginBase>(tmpresp);
                tmplogin = tmpblogin.data;
                //if (tmplogin.session_token != null)
                {
                    pairs =
                    [
                        new KeyValuePair<string, string>("username", Username),
                        new KeyValuePair<string, string>("password", Password),
                        new KeyValuePair<string, string>("tfa", otp),
                        new KeyValuePair<string, string>("token", tmplogin.session_token),
                        //pairs.Add(new KeyValuePair<string, string>("c", "secret"));
                        new KeyValuePair<string, string>("secret", secret),
                    ];
                    Content = new FormUrlEncodedContent(pairs);
                    response = await Client.PostAsync($"{URLInUse}/login.php", Content);
                    resp = await response.Content.ReadAsStringAsync();
                    tmpresp = resp;
                    tmpblogin = Parse<bitvestLoginBase>(tmpresp);
                    //Weights = tmpblogin.currency_weight;
                    Limits = tmpblogin.rate_limits;

                    tmplogin = tmpblogin.data;
                    if (tmplogin?.self_total_bets_dice == null)
                    {
                        using var refusal = JsonDocument.Parse(resp);
                        _logger?.LogWarning("Bitvest refused the login: {Reason}", Message(refusal.RootElement));
                        callLoginFinished(false);
                        return false;
                    }
                    if (Currencies[0].ToLower() == "btc")
                    {
                        Stats.Balance = decimal.Parse(tmplogin.balance ?? "0", System.Globalization.NumberFormatInfo.InvariantInfo);
                        Stats.Wagered = decimal.Parse(tmplogin.self_total_bet_dice ?? "0", System.Globalization.NumberFormatInfo.InvariantInfo);
                        Stats.Profit = decimal.Parse(tmplogin.self_total_won_dice ?? "0", System.Globalization.NumberFormatInfo.InvariantInfo);

                    }
                    else if (Currencies[0].ToLower() == "eth")
                    {
                        Stats.Balance = decimal.Parse(tmplogin.balance_ether ?? "0", System.Globalization.NumberFormatInfo.InvariantInfo);
                        Stats.Wagered = decimal.Parse(tmplogin.self_total_bet_ether ?? "0", System.Globalization.NumberFormatInfo.InvariantInfo);
                        Stats.Profit = decimal.Parse(tmplogin.self_total_won_ether ?? "0", System.Globalization.NumberFormatInfo.InvariantInfo);
                    }
                    else if (Currencies[0].ToLower() == "ltc")
                    {
                        Stats.Balance = decimal.Parse(tmplogin.balance_litecoin ?? "0", System.Globalization.NumberFormatInfo.InvariantInfo);
                        Stats.Wagered = decimal.Parse(tmplogin.self_total_bet_litecoin ?? "0", System.Globalization.NumberFormatInfo.InvariantInfo);
                        Stats.Profit = decimal.Parse(tmplogin.self_total_won_litecoin ?? "0", System.Globalization.NumberFormatInfo.InvariantInfo);
                    }
                    else if (Currencies[0].ToLower() == "bch")
                    {
                        Stats.Balance = decimal.Parse(tmplogin.balance_bcash ?? "0", System.Globalization.NumberFormatInfo.InvariantInfo);
                        Stats.Wagered = decimal.Parse(tmplogin.self_total_won_bcash ?? "0", System.Globalization.NumberFormatInfo.InvariantInfo);
                        Stats.Profit = decimal.Parse(tmplogin.self_total_won_bcash ?? "0", System.Globalization.NumberFormatInfo.InvariantInfo);
                    }
                    else if (Currencies[0].ToLower() == "doge")
                    {
                        Stats.Balance = decimal.Parse(tmplogin.balance_dogecoin ?? "0", System.Globalization.NumberFormatInfo.InvariantInfo);
                        Stats.Wagered = decimal.Parse(tmplogin.self_total_won_dogecoin ?? "0", System.Globalization.NumberFormatInfo.InvariantInfo);
                        Stats.Profit = decimal.Parse(tmplogin.self_total_won_dogecoin ?? "0", System.Globalization.NumberFormatInfo.InvariantInfo);
                    }
                    else
                    {
                        Stats.Balance = decimal.Parse(tmplogin.token_balance ?? "0", System.Globalization.NumberFormatInfo.InvariantInfo);
                    }
                    accesstoken = tmplogin.session_token;
                    secret = tmpblogin.account.secret;
                    Stats.Bets = int.Parse(tmplogin.self_total_bets_dice.Replace(",", ""), System.Globalization.NumberFormatInfo.InvariantInfo);
                    Stats.Wins = 0;
                    Stats.Losses = 0;
                    seed = tmpblogin.last_user_seed;

                    lastupdate = DateTime.Now;
                    isbv = true;
                    pw = Password;
                    new Thread(new ThreadStart(GetBalanceThread)).Start();
                    lasthash = tmpblogin.server_hash;
                    this.CanTip = tmpblogin.tip.enabled;
                    callLoginFinished(true);
                    return true;
                }
               /* else
                {
                    callLoginFinished(false);
                    return false;
                }*/

            }
            catch (AggregateException e)
            {
                _logger?.LogError(e.ToString());
                callLoginFinished(false);
                return false;
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                callLoginFinished(false);
                return false;
            }
            callLoginFinished(false);
        }


        static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            NumberHandling = JsonNumberHandling.AllowReadingFromString
        };

        /// <summary>
        /// Bitvest has mixed "a-b" and "a_b" key styles (e.g. "session-token" became "session_token").
        /// Normalise every key to underscores so the models match either form.
        /// </summary>
        static T Parse<T>(string json)
        {
            JsonNode node = JsonNode.Parse(json);
            return node == null ? default : NormalizeKeys(node).Deserialize<T>(JsonOptions);
        }

        static JsonNode NormalizeKeys(JsonNode node)
        {
            if (node is JsonObject obj)
            {
                var result = new JsonObject();
                foreach (var key in obj.Select(x => x.Key).ToList())
                {
                    JsonNode value = obj[key];
                    obj.Remove(key);
                    result[key.Replace('-', '_')] = value == null ? null : NormalizeKeys(value);
                }
                return result;
            }
            if (node is JsonArray arr)
            {
                var items = arr.ToList();
                arr.Clear();
                var result = new JsonArray();
                foreach (var item in items)
                    result.Add(item == null ? null : NormalizeKeys(item));
                return result;
            }
            return node;
        }

        void UpdateToken(string token)
        {
            if (!string.IsNullOrWhiteSpace(token))
                accesstoken = token;
        }

        public override string GenerateNewClientSeed()
        {
            string s = "";
            string chars = "0123456789abcdef";
            int length = Random.Next(8, 64);
            while (s.Length <= length)
            {
                s += chars[Random.Next(0, chars.Length)];
            }

            return s;
        }
        public async Task<DiceBet> PlaceDiceBet(PlaceDiceBet BetDetails)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(seed))
                    seed = GenerateNewClientSeed();
                decimal amount = BetDetails.Amount;
                decimal chance = BetDetails.Chance;
                bool High = BetDetails.High;

                decimal tmpchance = High ? DiceSettings.MaxRoll - chance + 0.0001m : chance - 0.0001m;
                List<KeyValuePair<string, string>> pairs = new List<KeyValuePair<string, string>>();

                pairs.Add(new KeyValuePair<string, string>("bet", (amount).ToString("0.00000000",System.Globalization.NumberFormatInfo.InvariantInfo)));
                pairs.Add(new KeyValuePair<string, string>("target", tmpchance.ToString("0.0000", System.Globalization.NumberFormatInfo.InvariantInfo)));
                pairs.Add(new KeyValuePair<string, string>("side", High ? "high" : "low"));
                pairs.Add(new KeyValuePair<string, string>("act", "play_dice"));
                pairs.Add(new KeyValuePair<string, string>("currency", CurrencyMap[CurrentCurrency]));
                pairs.Add(new KeyValuePair<string, string>("secret", secret));
                pairs.Add(new KeyValuePair<string, string>("token", accesstoken));
                pairs.Add(new KeyValuePair<string, string>("user_seed", seed));
                pairs.Add(new KeyValuePair<string, string>("v", "65535"));


                FormUrlEncodedContent Content = new FormUrlEncodedContent(pairs);
                var response = await Client.PostAsync("action.php", Content);
                string sEmitResponse = await response.Content.ReadAsStringAsync();
                Lastbet = DateTime.Now;
                try
                {
                    bitvestbet tmp = Parse<bitvestbet>(sEmitResponse);
                    UpdateToken(tmp?.data?.session_token);
                    if (tmp.success)
                    {
                        DiceBet resbet = new DiceBet
                        {
                            TotalAmount = amount,
                            DateValue = DateTime.Now,
                            Chance = chance,
                            High = High,
                            ClientSeed = seed,
                            ServerHash = tmp.server_hash,
                            ServerSeed = tmp.server_seed,
                            Roll = (decimal)tmp.game_result.roll,
                            Profit = tmp.game_result.win == 0 ? -amount : (decimal)tmp.game_result.win - amount,
                            Nonce = long.Parse(tmp.player_seed.Substring(tmp.player_seed.IndexOf("|") + 1)),
                            BetID = tmp.game_id.ToString(),
                            Currency = CurrentCurrency

                        };
                        resbet.Guid = BetDetails.GUID;
                        Stats.Bets++;
                        lasthash = tmp.server_hash;
                        bool Win = (((bool)High ? (decimal)tmp.game_result.roll > (decimal)DiceSettings.MaxRoll - (decimal)(chance) : (decimal)tmp.game_result.roll < (decimal)(chance)));
                        if (Win)
                            Stats.Wins++;
                        else Stats.Losses++;
                        Stats.Wagered += amount;
                        Stats.Profit += resbet.Profit;
                        Stats.Balance = decimal.Parse(CurrencyMap[CurrentCurrency].ToLower() == "bitcoins" ?
                                tmp.data.balance :
                                CurrencyMap[CurrentCurrency].ToLower() == "ethers" ? tmp.data.balance_ether
                                : CurrencyMap[CurrentCurrency].ToLower() == "litecoins" ? tmp.data.balance_litecoin :
                                CurrencyMap[CurrentCurrency].ToLower() == "dogecoins" ? tmp.data.balance_dogecoin :
                                CurrencyMap[CurrentCurrency].ToLower() == "bcash" ? tmp.data.balance_bcash : tmp.data.token_balance,
                            System.Globalization.NumberFormatInfo.InvariantInfo);

                        callBetFinished(resbet);
                        retrycount = 0;
                        return resbet;
                    }
                    else
                    {
                        ErrorType type = ErrorType.Unknown;
                        if (tmp.msg == "Invalid target")
                        {
                            type = ErrorType.InvalidBet;
                        }
                        else if (tmp.msg == "Insufficient Funds")
                        {
                            type = ErrorType.BalanceTooLow;
                        }

                        else if (tmp.msg?.ToLower() == "bet rate limit exceeded")
                        {

                        }
                        else
                        {

                        }
                        callError(tmp.msg, false, type);
                        callNotify(tmp.msg);
                    }
                }
                catch (Exception e)
                {
                    callError("An unknown error has occurred", false, ErrorType.Unknown);
                    _logger?.LogError(e.ToString());
                }
            }
            catch (Exception e2)
            {
                _logger?.LogError(e2.ToString());
                callError("An unknown error has occurred", false, ErrorType.Unknown);
            }
            return null;
        }

        void GetBalanceThread()
        {

            while (isbv)
            {
                if (accesstoken != "" && ((DateTime.Now - lastupdate).TotalSeconds > 10 || ForceUpdateStats))
                {
                    UpdateStats();
                }
                Thread.Sleep(1000);
            }
        }

        protected override async Task<SiteStats> _UpdateStats()
        {
            try
            {
                lastupdate = DateTime.Now;
                ForceUpdateStats = false;
                List<KeyValuePair<string, string>> pairs = new List<KeyValuePair<string, string>>();
                pairs.Add(new KeyValuePair<string, string>("c", "99999999"));
                pairs.Add(new KeyValuePair<string, string>("g[]", "999999999"));
                pairs.Add(new KeyValuePair<string, string>("k", "0"));
                pairs.Add(new KeyValuePair<string, string>("m", "99999899"));
                pairs.Add(new KeyValuePair<string, string>("u", "0"));
                pairs.Add(new KeyValuePair<string, string>("self_only", "1"));

                HttpResponseMessage resp1 = await Client.GetAsync("");
                string s1 = "";
                if (resp1.IsSuccessStatusCode)
                {
                    s1 = await resp1.Content.ReadAsStringAsync();
                    //Parent.DumpLog("BE login 2.1", 7);
                }
                else
                {
                    if (resp1.StatusCode == HttpStatusCode.ServiceUnavailable)
                    {
                        s1 = await resp1.Content.ReadAsStringAsync();
                    }
                }

                FormUrlEncodedContent Content = new FormUrlEncodedContent(pairs);
                resp1 = await Client.PostAsync($"{URLInUse}/update.php", Content);
                string sEmitResponse = await resp1.Content.ReadAsStringAsync();

                BivestGetBalanceRoot tmpbase = Parse<BivestGetBalanceRoot>(sEmitResponse);
                UpdateToken(tmpbase?.data?.session_token);
                if (tmpbase != null)
                {
                    if (tmpbase.data != null)
                    {
                        switch (CurrentCurrency)
                        {
                            //"btc", "tok", "ltc", "eth", "doge","bch" 
                            case "btc":
                                Stats.Balance = (decimal)tmpbase.data.balance; break;
                            case "tok":
                                Stats.Balance = (decimal)tmpbase.data.token_balance; break;
                            case "ltc":
                                Stats.Balance = (decimal)tmpbase.data.litecoin_balance; break;
                            case "eth": Stats.Balance = (decimal)tmpbase.data.ether_balance; break;
                            case "doge": Stats.Balance = (decimal)tmpbase.data.balance_dogecoin; break;
                            case "bch": Stats.Balance = (decimal)tmpbase.data.balance_bcash; break;
                            default:
                                Stats.Balance = (decimal)tmpbase.data.token_balance; break;
                        }

                        return Stats;
                    }
                }
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
            }
            return null;
        }

        public override int _TimeToBet(PlaceBet BetDetails)
        {
            if (BetDetails is PlaceDiceBet)
            {

                decimal weight = 1;



                for (int i = Limits.Length - 1; i >= 0; i--)
                {
                    if (i == Limits.Length - 1 && ((decimal)(BetDetails as PlaceDiceBet).Amount * weight) >= DoubleDecimal.FromDouble(Limits[i]) * 0.00000001m)
                    {
                        return 0;

                    }
                    else if (((decimal)(decimal)(BetDetails as PlaceDiceBet).Amount * weight) >= DoubleDecimal.FromDouble(Limits[i]) * 0.00000001m)
                    {
                        int timeleft = (int)(((decimal)(DateTime.Now - Lastbet).TotalSeconds - (1.0m / ((decimal)i + 1.0m))) * 1000m);
                        return -timeleft;

                    }
                }
            }

            return 0;
        }

        protected override async Task<bool> _Withdraw(string Address, decimal Amount)
        {
            string address = Address?.Trim();
            string failure = "A withdrawal needs an address and an amount.";
            if (!string.IsNullOrEmpty(address) && Amount > 0)
            {
                await Task.Delay(500);
                failure = await MoveMoney(
                    "withdrawal",
                    $"withdraw {Amount} {CurrentCurrency.ToUpper()} to {address}",
                    new Dictionary<string, string>
                    {
                        ["act"] = "withdraw",
                        ["currency"] = CurrentCurrency.ToLower(),
                        ["quantity"] = Amount.ToString("0.00000000", System.Globalization.NumberFormatInfo.InvariantInfo),
                        ["address"] = address,
                        ["password"] = pw,
                        ["pin"] = "",
                        ["tfa"] = ""
                    });
            }
            if (failure != null)
                callError(failure, false, ErrorType.Withdrawal);
            callWithdrawalFinished(failure == null, failure ?? "");
            return failure == null;
        }

        /// <summary>
        /// Sends a tip or withdrawal, asking the user for a PIN or 2FA code if the site turns it down for
        /// lack of one. Returns null once the site has confirmed it, otherwise the reason it failed.
        /// </summary>
        async Task<string> MoveMoney(string what, string action, Dictionary<string, string> fields)
        {
            try
            {
                while (true)
                {
                    JsonElement answer = await PostAction(fields);
                    JsonElement? success = answer.Get("success");
                    if (success?.ValueKind == JsonValueKind.True || success?.AsNumber() == 1)
                        return null;
                    bool needsTfa = success?.AsNumber() == -1;
                    if (!needsTfa && success?.ValueKind != JsonValueKind.False && success?.AsNumber() != 0)
                        throw new InvalidOperationException("Bitvest did not say whether it worked: " + answer);

                    // from here on the site has refused, so nothing was sent and it is safe to send it again
                    string message = Message(answer);
                    if (answer.GetBool("reauth-captcha-required") == true || answer.GetBool("webauthn_required") == true)
                        return $"Bitvest wants a captcha or security key for this {what}, so it has to be done on the site.";
                    string field = needsTfa ? "tfa" : "pin";
                    bool canAsk = fields.TryGetValue(field, out string given) && given == "" && OnCodeRequired != null;
                    if (!canAsk || !needsTfa && !System.Text.RegularExpressions.Regex.IsMatch(message, @"\bPIN\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                        return message;
                    string code = await CallCodeRequired($"Enter your Bitvest {(needsTfa ? "2FA code" : "PIN")} to {action}");
                    if (code == null)
                        return "No code was entered, so nothing was sent.";
                    fields[field] = code;
                }
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                return $"The site did not confirm the {what}. It might have gone through: check your balance before trying again.";
            }
        }

        /// <summary>Posts one of the site's account forms. Throws if the answer cannot be read.</summary>
        async Task<JsonElement> PostAction(Dictionary<string, string> fields)
        {
            var form = new Dictionary<string, string>(fields)
            {
                ["token"] = accesstoken,
                ["c"] = "99999999",
                ["secret"] = secret ?? ""
            };
            var response = await Client.PostAsync("action.php", new FormUrlEncodedContent(form));
            string content = await response.Content.ReadAsStringAsync();
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(content);
            JsonElement answer = document.RootElement.Clone();
            JsonElement? data = answer.Get("data");
            UpdateToken(data?.GetText("session_token") ?? data?.GetText("session-token"));
            return answer;
        }

        /// <summary>The site's message, which can be a list and can hold html.</summary>
        static string Message(JsonElement answer)
        {
            string message = answer.Get("msg") is JsonElement { ValueKind: JsonValueKind.Array } list
                ? string.Join(" ", list.EnumerateArray().Select(x => x.ToString()))
                : answer.GetText("msg");
            message = WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(message ?? "", "<[^>]*>", " ")).Trim();
            return message == "" ? "The site refused, and gave no reason." : message;
        }

        protected override IGameResult _GetLucky(string ServerSeed, string ClientSeed, int Nonce, Games game)
        {
            //HMACSHA512 betgenerator = HMACSHA512.Create();
            int charstouse = 5;
            string source = ServerSeed + "|" + ClientSeed;
            string hex = Hash.HMAC512(ServerSeed, $"{ClientSeed}|{Nonce}");

            if (game == Games.Dice)
            {
                for (int i = 0; i < hex.Length; i += charstouse)
                {

                    string s = hex.ToString().Substring(i, charstouse);

                    decimal lucky = int.Parse(s, System.Globalization.NumberStyles.HexNumber);
                    if (lucky < 1000000)
                        return new DiceResult { Roll = lucky / 10000m };
                }
            }
            return null;
        }

        protected override async Task<bool> _SendTip(string Username, decimal Amount)
        {
            string name = Username?.Trim();
            string failure = "A tip needs a username and an amount.";
            if (!string.IsNullOrEmpty(name) && Amount > 0)
            {
                string recipient = null;
                try
                {
                    // the site only takes a tip with the token it gives out for the recipient
                    JsonElement answer = await PostAction(new Dictionary<string, string> { ["act"] = "tip_recipient", ["username"] = name });
                    if (answer.GetBool("success") == true)
                        recipient = answer.GetText("recipient_token");
                    failure = string.IsNullOrEmpty(answer.GetText("msg")) ? $"There is no user called {name}." : Message(answer);
                }
                catch (Exception e)
                {
                    _logger?.LogError(e.ToString());
                    failure = "An error occured before the tip was sent.";
                }
                if (!string.IsNullOrEmpty(recipient))
                    failure = await MoveMoney(
                        "tip",
                        $"tip {Amount} {CurrentCurrency.ToUpper()} to {name}",
                        new Dictionary<string, string>
                        {
                            ["act"] = "send_tip",
                            ["currency"] = CurrentCurrency.ToLower(),
                            ["username"] = name,
                            ["quantity"] = Amount.ToString("0.00000000", System.Globalization.NumberFormatInfo.InvariantInfo),
                            ["pin"] = "",
                            ["recipient_token"] = recipient
                        });
            }
            if (failure != null)
                callError(failure, false, ErrorType.Tip);
            callTipFinished(failure == null, failure ?? "");
            return failure == null;
        }

        /// <summary>
        /// Reads the server seed of a dice bet from the site's public result page. Until the seed is
        /// reset the page only has its hash.
        /// </summary>
        protected override async Task<string> _GetSeed(string BetID)
        {
            try
            {
                if (!long.TryParse(BetID, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long id))
                {
                    callError($"{BetID} is not a Bitvest bet.", false, ErrorType.Other);
                    return null;
                }
                string page = await Client.GetStringAsync($"{URLInUse}/results?game=dice&query={id}");
                string seed = ResultField(page, "server_seed");
                if (string.IsNullOrEmpty(seed))
                    callError($"The site has no server seed for bet {BetID}.", false, ErrorType.Other);
                else if (ResultField(page, "server_seed_type") != "seed")
                    callError("The server seed of this bet is still in use. Reset your seed to reveal it.", false, ErrorType.Other);
                else
                    return seed;
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                callError("An error occured while trying to get the server seed.", false, ErrorType.Other);
            }
            return null;
        }

        /// <summary>The value of the input with a class on the result page, or null if there is none.</summary>
        static string ResultField(string page, string name)
        {
            var input = System.Text.RegularExpressions.Regex.Match(page, $@"<input\b[^>]*\bclass=['""]{name}['""][^>]*>");
            var value = System.Text.RegularExpressions.Regex.Match(input.Value, @"\bvalue=['""]([^'""]*)['""]");
            return value.Success ? value.Groups[1].Value : null;
        }

        protected override async Task<SeedDetails> _ResetSeed()
        {

            List<KeyValuePair<string, string>> pairs = new List<KeyValuePair<string, string>>();

            pairs.Add(new KeyValuePair<string, string>("token", accesstoken));
            pairs.Add(new KeyValuePair<string, string>("secret", "0"));
            pairs.Add(new KeyValuePair<string, string>("act", "new_server_seed"));

            FormUrlEncodedContent Content = new FormUrlEncodedContent(pairs);
            var result = await Client.PostAsync("action.php", Content);
            string sEmitResponse = await result.Content.ReadAsStringAsync();
            SeedReset newSeed = Parse<SeedReset>(sEmitResponse);
            return new SeedDetails
            { 
                Nonce=0, 
                ServerHash=newSeed.server_hash,                  
                ServerSeed = newSeed.server_seed,
            };

        }

        protected override async Task<string> _SetClientSeed(string ClientSeed)
        {
            List<KeyValuePair<string, string>> pairs = new List<KeyValuePair<string, string>>();

            pairs.Add(new KeyValuePair<string, string>("token", accesstoken));
            pairs.Add(new KeyValuePair<string, string>("secret", "0"));
            pairs.Add(new KeyValuePair<string, string>("act", "change_seed"));
            pairs.Add(new KeyValuePair<string, string>("new_seed", ClientSeed));

            FormUrlEncodedContent Content = new FormUrlEncodedContent(pairs);
            var result = await Client.PostAsync("action.php", Content);
            string sEmitResponse = await result.Content.ReadAsStringAsync();
            this.seed = ClientSeed;
            return ClientSeed;
        }

        protected override Task<bool> _BrowserLogin()
        {
            throw new NotImplementedException();
        }

        public class bitvestLoginBase
        {
            [JsonPropertyName("update_interval")]
            public int update_interval { get; set; }
            public bitvestLogin data { get; set; }
            //public Chat chat { get; set; }
            //public Game game { get; set; }
            public bitvestAccount account { get; set; }
            [JsonPropertyName("rate_limits")]
            public double[] rate_limits { get; set; }
            [JsonPropertyName("last_user_seed")]
            public string last_user_seed { get; set; }
            [JsonPropertyName("server_hash")]
            public string server_hash { get; set; }
            public bitvesttip tip { get; set; }
        }

        public class bitvestLogin
        {
            public string balance { get; set; }
            [JsonPropertyName("balance_ether")]
            public string balance_ether { get; set; }
            [JsonPropertyName("balance_litecoin")]
            public string balance_litecoin { get; set; }
            [JsonPropertyName("balance_bcash")]
            public string balance_bcash { get; set; }
            [JsonPropertyName("balance_dogecoin")]
            public string balance_dogecoin { get; set; }
            /*public string pending_bitcoin { get; set; }
            public string pending_ether { get; set; }
            public string pending_litecoin { get; set; }
            public string pending_bcash { get; set; }
            public string pending_dogecoin { get; set; }*/
            [JsonPropertyName("token_balance")]
            public string token_balance { get; set; }
           /* public string self_username { get; set; }
            public object self_user_id { get; set; }
            public string self_type { get; set; }
            public object self_rank { get; set; }
            public object self_bet_rank { get; set; }
            public string recovery_address { get; set; }
            public Exchange_Rates exchange_rates { get; set; }
            public string context_content { get; set; }
            public string chat_announcement { get; set; }
            public string chat_event_announcement { get; set; }
            public int chatrooms { get; set; }*/
            [JsonPropertyName("session_token")]
            public string session_token { get; set; }
            /*public bool api_enabled { get; set; }
            public bool mystats_private { get; set; }
            public Divest_Lock divest_lock { get; set; }

            public string self_total_bet { get; set; }*/
            [JsonPropertyName("self_total_bet_ether")]
            public string self_total_bet_ether { get; set; }
            [JsonPropertyName("self_total_bet_litecoin")]
            public string self_total_bet_litecoin { get; set; }
            /*public string self_total_bet_bcash { get; set; }
            public string self_total_bet_dogecoin { get; set; }
            public string self_total_won { get; set; }*/
            [JsonPropertyName("self_total_won_ether")]
            public string self_total_won_ether { get; set; }
            [JsonPropertyName("self_total_won_litecoin")]
            public string self_total_won_litecoin { get; set; }
            [JsonPropertyName("self_total_won_bcash")]
            public string self_total_won_bcash { get; set; }
            [JsonPropertyName("self_total_won_dogecoin")]
            public string self_total_won_dogecoin { get; set; }
           /* public string self_profit_percent { get; set; }
            public string self_profit_percent_ether { get; set; }
            public string self_profit_percent_litecoin { get; set; }
            public string self_profit_percent_bcash { get; set; }
            public string self_profit_percent_dogecoin { get; set; }
            public string self_total_bets { get; set; }
            public string self_total_bet_roulette { get; set; }
            public string self_total_bet_roulette_ether { get; set; }
            public string self_total_bet_roulette_litecoin { get; set; }
            public string self_total_bet_roulette_bcash { get; set; }
            public string self_total_bet_roulette_dogecoin { get; set; }
            public string self_total_won_roulette { get; set; }
            public string self_total_won_roulette_ether { get; set; }
            public string self_total_won_roulette_litecoin { get; set; }
            public string self_total_won_roulette_bcash { get; set; }
            public string self_total_won_roulette_dogecoin { get; set; }
            public string self_profit_percent_roulette { get; set; }
            public string self_profit_percent_roulette_ether { get; set; }
            public string self_profit_percent_roulette_litecoin { get; set; }
            public string self_profit_percent_roulette_bcash { get; set; }
            public string self_profit_percent_roulette_dogecoin { get; set; }
            public string self_total_bets_roulette { get; set; }
            public string self_total_bet_slot { get; set; }
            public string self_total_bet_slot_ether { get; set; }
            public string self_total_bet_slot_litecoin { get; set; }
            public string self_total_bet_slot_bcash { get; set; }
            public string self_total_bet_slot_dogecoin { get; set; }
            public string self_total_won_slot { get; set; }
            public string self_total_won_slot_ether { get; set; }
            public string self_total_won_slot_litecoin { get; set; }
            public string self_total_won_slot_bcash { get; set; }
            public string self_total_won_slot_dogecoin { get; set; }
            public string self_profit_percent_slot { get; set; }
            public string self_profit_percent_slot_ether { get; set; }
            public string self_profit_percent_slot_litecoin { get; set; }
            public string self_profit_percent_slot_bcash { get; set; }
            public string self_profit_percent_slot_dogecoin { get; set; }
            public string self_total_bets_slot { get; set; }
            public string self_total_bet_bitspin { get; set; }
            public string self_total_bet_bitspin_ether { get; set; }
            public string self_total_bet_bitspin_litecoin { get; set; }
            public string self_total_bet_bitspin_bcash { get; set; }
            public string self_total_bet_bitspin_dogecoin { get; set; }
            public string self_total_won_bitspin { get; set; }
            public string self_total_won_bitspin_ether { get; set; }
            public string self_total_won_bitspin_litecoin { get; set; }
            public string self_total_won_bitspin_bcash { get; set; }
            public string self_total_won_bitspin_dogecoin { get; set; }
            public string self_profit_percent_bitspin { get; set; }
            public string self_profit_percent_bitspin_ether { get; set; }
            public string self_profit_percent_bitspin_litecoin { get; set; }
            public string self_profit_percent_bitspin_bcash { get; set; }
            public string self_profit_percent_bitspin_dogecoin { get; set; }
            public string self_total_bets_bitspin { get; set; }*/
            [JsonPropertyName("self_total_bet_dice")]
            public string self_total_bet_dice { get; set; }
            /*public string self_total_bet_dice_ether { get; set; }
            public string self_total_bet_dice_litecoin { get; set; }
            public string self_total_bet_dice_bcash { get; set; }
            public string self_total_bet_dice_dogecoin { get; set; }*/
            [JsonPropertyName("self_total_won_dice")]
            public string self_total_won_dice { get; set; }
            //public string self_total_won_dice_ether { get; set; }
            //public string self_total_won_dice_litecoin { get; set; }
            //public string self_total_won_dice_bcash { get; set; }
            //public string self_total_won_dice_dogecoin { get; set; }
            //public string self_profit_percent_dice { get; set; }
            //public string self_profit_percent_dice_ether { get; set; }
            //public string self_profit_percent_dice_litecoin { get; set; }
            //public string self_profit_percent_dice_bcash { get; set; }
            //public string self_profit_percent_dice_dogecoin { get; set; }
            [JsonPropertyName("self_total_bets_dice")]
            public string self_total_bets_dice { get; set; }
            //public string self_total_bet_keno { get; set; }
            //public string self_total_bet_keno_ether { get; set; }
            //public string self_total_bet_keno_litecoin { get; set; }
            //public string self_total_bet_keno_bcash { get; set; }
            //public string self_total_bet_keno_dogecoin { get; set; }
            //public string self_total_won_keno { get; set; }
            //public string self_total_won_keno_ether { get; set; }
            //public string self_total_won_keno_litecoin { get; set; }
            //public string self_total_won_keno_bcash { get; set; }
            //public string self_total_won_keno_dogecoin { get; set; }
            //public string self_profit_percent_keno { get; set; }
            //public string self_profit_percent_keno_ether { get; set; }
            //public string self_profit_percent_keno_litecoin { get; set; }
            //public string self_profit_percent_keno_bcash { get; set; }
            //public string self_profit_percent_keno_dogecoin { get; set; }
            //public string self_total_bets_keno { get; set; }
            //public string self_total_bet_plinko { get; set; }
            //public string self_total_bet_plinko_ether { get; set; }
            //public string self_total_bet_plinko_litecoin { get; set; }
            //public string self_total_bet_plinko_bcash { get; set; }
            //public string self_total_bet_plinko_dogecoin { get; set; }
            //public string self_total_won_plinko { get; set; }
            //public string self_total_won_plinko_ether { get; set; }
            //public string self_total_won_plinko_litecoin { get; set; }
            //public string self_total_won_plinko_bcash { get; set; }
            //public string self_total_won_plinko_dogecoin { get; set; }
            //public string self_profit_percent_plinko { get; set; }
            //public string self_profit_percent_plinko_ether { get; set; }
            //public string self_profit_percent_plinko_litecoin { get; set; }
            //public string self_profit_percent_plinko_bcash { get; set; }
            //public string self_profit_percent_plinko_dogecoin { get; set; }
            //public string self_total_bets_plinko { get; set; }
            //public string self_bits_dropped { get; set; }
            //public string self_btc_tickets { get; set; }
            //public string self_tok_tickets { get; set; }
            //public string level_exp { get; set; }
            //public object mod_active_list { get; set; }
            //public bool fee_warning { get; set; }
            //public string self_ref_count { get; set; }
            //public string self_2ref_count { get; set; }
            //public string self_3ref_count { get; set; }
            //public string self_ref_total_profit { get; set; }
            //public string self_ref_total_profit_eth { get; set; }
            //public string self_ref_total_profit_ltc { get; set; }
            //public string self_ref_total_profit_bch { get; set; }
            //public string self_ref_total_profit_doge { get; set; }

        }

       

        public class Bitcoins
        {
            public string plinko { get; set; }
            public string dice { get; set; }
            public string roulette { get; set; }
            public string bitspin { get; set; }
            public string slot { get; set; }
            public string keno { get; set; }
        }

        public class Ethers
        {
            public string plinko { get; set; }
            public string dice { get; set; }
            public string roulette { get; set; }
            public string bitspin { get; set; }
            public string slot { get; set; }
            public string keno { get; set; }
        }

        public class Litecoins
        {
            public string plinko { get; set; }
            public string dice { get; set; }
            public string roulette { get; set; }
            public string bitspin { get; set; }
            public string slot { get; set; }
            public string keno { get; set; }
        }

        public class Bcash
        {
            public string plinko { get; set; }
            public string dice { get; set; }
            public string roulette { get; set; }
            public string bitspin { get; set; }
            public string slot { get; set; }
            public string keno { get; set; }
        }

        public class Dogecoins
        {
            public string plinko { get; set; }
            public string dice { get; set; }
            public string roulette { get; set; }
            public string bitspin { get; set; }
            public string slot { get; set; }
            public string keno { get; set; }
        }

        public class Chat
        {
            [JsonPropertyName("max_id")]
            public long max_id { get; set; }
            public object msg { get; set; }
            public object delete { get; set; }
        }

        public class Game
        {
            [JsonPropertyName("max_id")]
            public long[] max_id { get; set; }
            public object data { get; set; }
        }


        public class DivestLock
        {
            public bool locked { get; set; }
            [JsonPropertyName("lock_str")]
            public string lock_str { get; set; }
        }

        public class GlobalInvestMargin
        {
            public Bitcoins bitcoins { get; set; }
            public Ethers ethers { get; set; }
            public Litecoins litecoins { get; set; }
            public Bcash bcash { get; set; }
            public Dogecoins dogecoins { get; set; }
        }

        public class Tfa
        {
            public bool enabled { get; set; }
            public object tfakey { get; set; }
        }


        public class Account
        {
            public object type { get; set; }
            public object address { get; set; }
            [JsonPropertyName("address_eth")]
            public object address_eth { get; set; }
            [JsonPropertyName("address_ltc")]
            public object address_ltc { get; set; }
            [JsonPropertyName("address_bch")]
            public object address_bch { get; set; }
            [JsonPropertyName("address_doge")]
            public object address_doge { get; set; }
            public string secret { get; set; }
        }

        public class Invest
        {
            public object[] active { get; set; }
            public object[] complete { get; set; }
        }


        public class BitVestGetBalance
        {
            public string session_token { get; set; }
            [JsonPropertyName("self_user_id")]
            public int self_user_id { get; set; }
            [JsonPropertyName("self_username")]
            public string self_username { get; set; }
            public decimal balance { get; set; }
            [JsonPropertyName("token_balance")]
            public decimal token_balance { get; set; }
            [JsonPropertyName("ether_balance")]
            public decimal ether_balance { get; set; }
            [JsonPropertyName("litecoin_balance")]
            public decimal litecoin_balance { get; set; }
            [JsonPropertyName("balance_dogecoin")]
            public decimal balance_dogecoin { get; set; }
            [JsonPropertyName("balance_bcash")]
            public decimal balance_bcash { get; set; }
            public decimal pending { get; set; }
            [JsonPropertyName("ether_pending")]
            public decimal ether_pending { get; set; }
            [JsonPropertyName("litecoin_pending")]
            public decimal litecoin_pending { get; set; }
            public string address { get; set; }
            [JsonPropertyName("ether_address")]
            public string ether_address { get; set; }
            [JsonPropertyName("litecoin_address")]
            public string litecoin_address { get; set; }
            [JsonPropertyName("total_bet")]
            public decimal total_bet { get; set; }
            [JsonPropertyName("total_won")]
            public decimal total_won { get; set; }
            [JsonPropertyName("total_profit")]
            public decimal total_profit { get; set; }
            [JsonPropertyName("token_total_bet")]
            public decimal token_total_bet { get; set; }
            [JsonPropertyName("token_total_won")]
            public decimal token_total_won { get; set; }
            [JsonPropertyName("token_total_profit")]
            public decimal token_total_profit { get; set; }
            [JsonPropertyName("ether_total_bet")]
            public decimal ether_total_bet { get; set; }
            [JsonPropertyName("ether_total_won")]
            public decimal ether_total_won { get; set; }
            [JsonPropertyName("ether_total_profit")]
            public decimal ether_total_profit { get; set; }
            [JsonPropertyName("litecoin_total_bet")]
            public decimal litecoin_total_bet { get; set; }
            [JsonPropertyName("litecoin_total_won")]
            public decimal litecoin_total_won { get; set; }
            [JsonPropertyName("litecoin_total_profit")]
            public decimal litecoin_total_profit { get; set; }
            [JsonPropertyName("dogecoin_total_bet")]
            public decimal dogecoin_total_bet { get; set; }
            [JsonPropertyName("dogecoin_total_won")]
            public decimal dogecoin_total_won { get; set; }
            [JsonPropertyName("dogecoin_total_profit")]
            public decimal dogecoin_total_profit { get; set; }
            [JsonPropertyName("bcash_total_bet")]
            public decimal bcash_total_bet { get; set; }
            [JsonPropertyName("bcash_total_won")]
            public decimal bcash_total_won { get; set; }
            [JsonPropertyName("bcash_total_profit")]
            public decimal bcash_total_profit { get; set; }
            public decimal bets { get; set; }
            [JsonPropertyName("server_hash")]
            public string server_hash { get; set; }
        }

        public class BivestGetBalanceRoot
        {
            public BitVestGetBalance data { get; set; }
        }

        public class bitvesttip
        {
            public bool enabled { get; set; }
        }
        public class bitvestAccount
        {
            public string type { get; set; }
            public string address { get; set; }
            public string secret { get; set; }

        }

        public class bitvestbet
        {
            public bool success { get; set; }
            public string msg { get; set; }
            public bitvestbetdata data { get; set; }
            [JsonPropertyName("game_result")]
            public bitvestgameresult game_result { get; set; }
            [JsonPropertyName("game_id")]
            public long game_id { get; set; }
            public string result { get; set; }
            [JsonPropertyName("server_seed")]
            public string server_seed { get; set; }
            [JsonPropertyName("server_hash")]
            public string server_hash { get; set; }
            [JsonPropertyName("player_seed")]
            public string player_seed { get; set; }
        }

        public class SeedReset
        {
            public bool success { get; set; }
            [JsonPropertyName("server_seed")]
            public string server_seed { get; set; }
            [JsonPropertyName("server_hash")]
            public string server_hash { get; set; }
        }


        public class bitvestbetdata
        {
            public string session_token { get; set; }
            public string balance { get; set; }
            public string pending { get; set; }
            [JsonPropertyName("balance_ether")]
            public string balance_ether { get; set; }
            [JsonPropertyName("token_balance")]
            public string token_balance { get; set; }
            [JsonPropertyName("balance_litecoin")]
            public string balance_litecoin { get; set; }
            [JsonPropertyName("balance_dogecoin")]
            public string balance_dogecoin { get; set; }
            [JsonPropertyName("balance_bcash")]
            public string balance_bcash { get; set; }
            [JsonPropertyName("self_username")]
            public string self_username { get; set; }
            [JsonPropertyName("self_user_id")]
            public long self_user_id { get; set; }


        }
        public class bitvestgameresult
        {
            public decimal roll { get; set; }
            public decimal win { get; set; }
            [JsonPropertyName("total_bet")]
            public decimal total_bet { get; set; }
            public decimal multiplier { get; set; }
        }
        public class pdDeposit
        {
            public string address { get; set; }
        }
    }
}
