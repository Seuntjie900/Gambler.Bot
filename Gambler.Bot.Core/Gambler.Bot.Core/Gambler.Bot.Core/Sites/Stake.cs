using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.HiLo;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.RangeDice;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Helpers;
using Gambler.Bot.Core.Sites.Classes;
using Gambler.Bot.Core.SiteClient;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using static Gambler.Bot.Core.Sites.PrimeDice;

namespace Gambler.Bot.Core.Sites
{
    public class Stake : BaseSite, iDice, iLimbo, iCrash, iHiLo//, iRangeDice
    {
        protected string URL = "/_api/graphql";
        protected string RolName = "primediceRoll";
        protected string GameName = "CasinoGamePrimedice";
        protected string StatGameName = "primedice";

        string accesstoken = "";
        DateTime LastSeedReset = new DateTime();
        public bool ispd = false;
        string username = "";
        long uid = 0;
        DateTime lastupdate = new DateTime();

        public Stake(ILogger logger) : base(logger)
        {
            StaticLoginParams = new LoginParameter[] { new LoginParameter("API Key", true, true, false, true) };
            //this.MaxRoll = 100m;
            this.SiteAbbreviation = "ST";
            this.SiteName = "Stake";
            this.SiteURL = "https://stake.com/?c=sdicebot";
            this.Mirrors = new List<string>
            {
                "https://stake.com", "https://stake.bet", "https://stake.games", "https://staketr.com", "https://staketr2.com", "https://staketr3.com", "https://staketr4.com", "https://staketr5.com", "https://stake.bz", "https://stake.jp",
                "https://stake.ac", "https://stake.icu", "https://stake.us", "https://stake.kim"
            };
            AffiliateCode = "?c=sdicebot";
            this.Stats = new SiteStats();
            this.TipUsingName = true;
            this.AutoInvest = false;
            this.AutoWithdraw = true;
            this.CanChangeSeed = true;
            this.CanChat = false;
            this.CanGetSeed = true;
            this.CanRegister = false;
            this.CanSetClientSeed = false;
            this.CanTip = true;
            this.CanVerify = true;
            this.AutoBank = true;
            this.SupportsBrowserLogin = false;
            this.NeedsBrowserBypass = true;
            this.Currencies = new string[]
            {
                "ETH", "BTC", "LTC", "DOGE", "BCH", "XRP", "TRX", "EOS", "BNB", "APE", "BUSD", "CRO",
                "DAI", "LINK", "POL", "SAND", "SHIB", "SOL", "TRUMP", "UNI", "USDC", "USDT", "AED", "ARS",
                "BAM", "BDT", "BHD", "BOB", "BRL", "CAD", "CLP", "CNY", "CRC", "DKK", "EGP", "EUR",
                "GHS", "GTQ", "HUF", "INR", "ILS", "IDR", "ISK", "JOD", "JPY", "KES", "KHR", "KRW",
                "KWD", "KZT", "MAD", "MXN", "MWK", "MYR", "NGN", "NOK", "NZD", "OMR", "PEN", "PHP",
                "PKR", "PLN", "QAR", "RUB", "RWF", "SAR", "SGD", "TND", "THB", "TRY", "TWD", "TZS",
                "UGX", "USD", "UZS", "VND", "XAF", "XOF", "ZAR", "ZMW", "AFN", "ALL", "AMD", "AOA",
                "AWG", "AZN", "BBD", "BGN", "BIF", "BMD", "BND", "BSD", "BTN", "BWP", "BYN", "BZD",
                "CDF", "CHF", "CLF", "CNH", "COP", "CVE", "CZK", "DJF", "DOP", "DZD", "ERN", "ETB",
                "FJD", "FKP", "GBP", "GEL", "GGP", "GIP", "GMD", "GNF", "GYD", "HKD", "HNL", "HRK",
                "HTG", "IMP", "IQD", "JEP", "JMD", "KGS", "KMF", "KYD", "LAK", "LKR", "LRD", "LSL",
                "LYD", "MDL", "MGA", "MKD", "MMK", "MNT", "MOP", "MRU", "MUR", "MVR", "MZN", "NAD",
                "NIO", "NPR", "PAB", "PGK", "PYG", "RON", "RSD", "SBD", "SCR", "SDG", "SEK", "SLE",
                "SOS", "SRD", "STN", "SVC", "SZL", "TJS", "TMT", "TOP", "TTD", "UAH", "UYU", "VES",
                "VUV", "WST", "YER", "LBP", "GOLD", "SWEEPS"
            };
            SupportedGames = new Games[] { Games.Dice, Games.Limbo, Games.Crash, Games.HiLo/*, Games.RangeDice*/ };
            CurrentCurrency = "btc";
            this.DiceBetURL = "https://stake.com/bet/{0}";
            //this.Edge = 2;
            NonceBased = true;
            URL = "/_api/graphql";
            RolName = "diceRoll";
            GameName = "BetGameDice";
            StatGameName = "dice";
            DiceSettings = new DiceConfig() { Edge = 1, MaxRoll = 100m };
            LimboSettings = new LimboConfig() { Edge = 1, MaxPayout = 1000000 };
            CrashSettings = new CrashConfig() { Edge = 1, IsMultiplayer = true };
            HiLoSettings = new HiLoConfig() { Edge = 1 };
            RangeDiceSettings = new RangeDiceConfig() { Edge = 1, MaxRoll = 100m, SupportsDouble = true };
        }


        public override void SetProxy(ProxyDetails ProxyInfo) { throw new NotImplementedException(); }

        protected override void _Disconnect()
        {
            ispd = false;
        }

        string userid = "";
        async Task OnWSConnected(GraphQL.Client.Http.GraphQLHttpClient client)
        {
        }


        public class PersonAndFilmsResponse
        {
        }

        protected override Task<bool> _Login(LoginParamValue[] LoginParams)
        {
            return _Login(LoginParams, 0);
        }
        protected async Task<bool> _Login(LoginParamValue[] LoginParams, int retry)
        {
            try
            {
                string APIKey = "";

                foreach (LoginParamValue x in LoginParams)
                {
                    if (x.Param.Name.ToLower() == "api key")
                        APIKey = x.Value;
                }
               
                //CookieContainer cookies = new CookieContainer();
                var cookies = await CallBypassRequired(URLInUse + AffiliateCode, ["__cf_bm"]);
                Client = await CreateClientAsync(new SiteClientOptions { BaseAddress = new Uri(URLInUse), Cookies = cookies.Cookies });



                foreach (var x in cookies.Headers)
                {
                    try
                    {
                        if (x.Key.ToLower() == "content-type"
                            || x.Key.ToLower() == "cookie"
                            || x.Key.ToLower() == "authorization"
                            || x.Key.ToLower() == "x-access-token")
                            continue;
                        Client.DefaultHeaders.Add(x.Key, x.Value);
                    }
                    catch (Exception ex)
                    {

                    }
                }
                Client.DefaultHeaders.Add("X-Access-Token", APIKey);
                Client.DefaultHeaders.Add("Authorization", "Bearer " + APIKey);
                GraphqlRequestPayload LoginReq = new GraphqlRequestPayload
                {
                    query =
                        "query DiceBotLogin{user {activeServerSeed { seedHash seed nonce} activeClientSeed{seed} id balances{available{currency amount}} statistic {game bets wins losses betAmount profit currency}}}",
                    operationName = "DiceBotLogin"
                };

                StringContent content = new StringContent(
                    JsonSerializer.Serialize(LoginReq),
                    Encoding.UTF8,
                    "application/json");
                
                var tmprequest = new HttpRequestMessage { Method = HttpMethod.Post, RequestUri = new Uri(URLInUse + URL), Content = content, Headers = { { "x-operation-name", "DiceBotLogin" }, { "x-operation-type", "query" } } };
                var resp = await Client.SendAsync(tmprequest);

                string respostring = await resp.Content.ReadAsStringAsync();
                int retriees = 0;
                if (!resp.IsSuccessStatusCode && retry < 5)
                {
                    //await CallCFCaptchaBypass(respostring);
                    await Task.Delay(Random.Next(50, 150) * retry);
                    return await _Login(LoginParams, ++retry);
                }
                var Resp = JsonSerializer.Deserialize<Payload>(respostring);
                pdUser user = Resp.data.user;
                userid = user.id;
                if (string.IsNullOrWhiteSpace(userid))
                    callLoginFinished(false);
                else
                {
                    foreach (Statistic x in user.statistic)
                    {
                        if (x.currency.ToLower() == CurrentCurrency.ToLower() && x.game == StatGameName)
                        {
                            this.Stats.Bets = (int)x.bets;
                            this.Stats.Wins = (int)x.wins;
                            this.Stats.Losses = (int)x.losses;
                            this.Stats.Profit = x.profit ?? 0;
                            this.Stats.Wagered = x.amount ?? 0;

                            break;
                        }
                    }
                    foreach (Balance x in user.balances)
                    {
                        if (x.available.currency.ToLower() == CurrentCurrency.ToLower())
                        {
                            this.Stats.Balance = x.available.amount ?? 0;
                            break;
                        }
                    }
                    callStatsUpdated(Stats);
                    callLoginFinished(true);
                    return true;
                }
            }
            catch (WebException e)
            {
                _logger?.LogError(e.ToString());
                if (e.Response != null)
                {
                }
                callLoginFinished(false);
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                callLoginFinished(false);
            }
            return false;
        }

        void GetBalanceThread()
        {
            try
            {
                while (ispd)
                {
                    if (userid != null && ((DateTime.Now - lastupdate).TotalSeconds >= 30 || ForceUpdateStats))
                    {
                        UpdateStats();
                    }
                    Thread.Sleep(1000);
                }
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
            }
        }

        int retrycount = 0;
        DateTime Lastbet = DateTime.Now;

        public DiceConfig DiceSettings { get; set; }

        public LimboConfig LimboSettings { get; set; }
        public RangeDiceConfig RangeDiceSettings { get; set; }

        public async Task<DiceBet> PlaceDiceBet(PlaceDiceBet BetDetails)
        {
            try
            {
                decimal amount = BetDetails.Amount;
                decimal chance = BetDetails.Chance;
                bool High = BetDetails.High;
                /*if (amount < 10000 && (DateTime.Now - Lastbet).TotalMilliseconds < 500)
                    {
                        Thread.Sleep((int)(500.0 - (DateTime.Now - Lastbet).TotalMilliseconds));
                    }*/
                decimal tmpchance = High ? DiceSettings.MaxRoll - chance : chance;

                //string query = "mutation {" + RolName + "(amount:" + amount.ToString("0.00000000", System.Globalization.NumberFormatInfo.InvariantInfo) + ", target:" + tmpchance.ToString("0.00", System.Globalization.NumberFormatInfo.InvariantInfo) + ",condition:" + (High ? "above" : "below") + ",currency:" + CurrentCurrency.ToLower() + ") { id iid nonce currency amount payout state { ... on " + GameName + " { result target condition } } createdAt serverSeed{seedHash seed nonce} clientSeed{seed} user{balances{available{amount currency}} statistic{game bets wins losses amount profit currency}}}}";
                //var primediceRoll = GQLClient.SendMutationAsync<dynamic>(new GraphQLRequest { Query = query }).Result;
                GraphqlRequestPayload betresult = new GraphqlRequestPayload
                {
                    query =
                        "mutation DiceRoll($amount: Float! \r\n  $target: Float!\r\n  $condition: CasinoGameDiceConditionEnum!\r\n  $currency: CurrencyEnum!\r\n  $identifier: String!){ diceRoll(amount: $amount, target: $target, condition: $condition, currency: $currency, identifier: $identifier) { id payoutMultiplier amountMultiplier nonce currency amount payout state { ... on CasinoGameDice { result target condition } } createdAt serverSeed{seedHash seed nonce} clientSeed{seed} user{balances{available{amount currency}} statistic{game bets wins losses betAmount profit currency}}}}",
                    variables =
                        new
                        {
                            amount = amount,
                            target = tmpchance,
                            condition = (High ? "above" : "below"),
                            currency = CurrentCurrency.ToLower(),
                            identifier = Random.Next().ToString()
                        },
                    operationName = "DiceRoll"
                };
                var response = await Client.PostAsync(
                    URLInUse + URL,
                    new StringContent(JsonSerializer.Serialize(betresult), Encoding.UTF8, "application/json"));
                var responsestring = await response.Content.ReadAsStringAsync();
                Payload ResponsePayload = System.Text.Json.JsonSerializer.Deserialize<Payload>(responsestring);
                if (ResponsePayload.errors != null && ResponsePayload.errors.Length > 0)
                {
                    string error = ResponsePayload.errors[0].message;
                    ErrorType errorType = ErrorType.Unknown;

                    if (error == ("Number too small."))
                    {
                        errorType = ErrorType.InvalidBet;
                    }
                    else if (error.StartsWith("Maximum bet exceeded"))
                    {
                        errorType = ErrorType.InvalidBet;
                    }
                    else if (error.StartsWith("Amount too small"))
                    {
                        errorType = ErrorType.InvalidBet;
                    }
                    else if (error.StartsWith("You do not have enough balance to do that."))
                    {
                        errorType = ErrorType.BalanceTooLow;
                    }

                    callError(error, false, errorType);
                    return null;
                }
                RollDice tmp = ResponsePayload.data.diceRoll;


                Lastbet = DateTime.Now;
                try
                {
                    lastupdate = DateTime.Now;
                    /*foreach (Statistic x in tmp.user?.statistic)
                        {
                            if (x.currency.ToLower() == CurrentCurrency.ToLower() && x.game == StatGameName)
                            {*/
                    DiceBet tmpbet = tmp.ToBet(DiceSettings.MaxRoll);
                    tmpbet.IsWin = tmpbet.GetWin(this.DiceSettings);
                    this.Stats.Bets++;
                    ;
                    this.Stats.Wins += tmpbet.IsWin ? 1 : 0;
                    ;
                    this.Stats.Losses += tmpbet.IsWin ? 0 : 1;
                    ;
                    this.Stats.Profit += tmpbet.Profit;
                    this.Stats.Wagered += tmpbet.TotalAmount;

                    /*}
                }*/
                    /*foreach (Balance x in tmp.user.balances)
                    {
                        if (x.available.currency.ToLower() == CurrentCurrency.ToLower())
                        {*/
                    this.Stats.Balance += tmpbet.Profit;
                    /*break;
                    }
                }*/


                    tmpbet.Guid = BetDetails.GUID;
                    callBetFinished(tmpbet);
                    retrycount = 0;
                    return tmpbet;
                }
                catch (Exception e)
                {
                    _logger?.LogError(e.ToString());
                    callNotify(
                        "Some kind of error happened. I don't really know graphql, so your guess as to what went wrong is as good as mine.");
                }
            }
            catch (Exception e2)
            {
                callNotify("Error occured while trying to bet, retrying in 30 seconds. Probably.");
                _logger?.LogError(e2.ToString());
            }
            return null;
        }

        protected override async Task<SiteStats> _UpdateStats()
        {
            try
            {
                ForceUpdateStats = false;
                lastupdate = DateTime.Now;

                GraphqlRequestPayload LoginReq = new GraphqlRequestPayload
                {
                    operationName = "DiceBotGetBalance",
                    query =
                        "query DiceBotGetBalance{user { activeServerSeed { seedHash seed nonce } activeClientSeed { seed } id balances { available { currency amount } } } }"
                };
                var Resp = await Client.PostAsync(
                    URLInUse + URL,
                    new StringContent(JsonSerializer.Serialize(LoginReq), Encoding.UTF8, "application/json"));
                string respostring = await Resp.Content.ReadAsStringAsync();
                pdUser user = JsonSerializer.Deserialize<Payload>(respostring)?.data.user;
                //GraphQLResponse< pdUser> Resp = GQLClient.SendMutationAsync< pdUser>(LoginReq).Result;
                if (user.statistic != null)
                    foreach (Statistic x in user.statistic)
                    {
                        if (x.currency.ToLower() == CurrentCurrency.ToLower() && x.game == StatGameName)
                        {
                            this.Stats.Bets = (int)x.bets;
                            this.Stats.Wins = (int)x.wins;
                            this.Stats.Losses = (int)x.losses;
                            this.Stats.Profit = x.profit ?? 0;
                            this.Stats.Wagered = x.amount ?? 0;
                            break;
                        }
                    }
                foreach (Balance x in user.balances)
                {
                    if (x.available.currency.ToLower() == CurrentCurrency.ToLower())
                    {
                        this.Stats.Balance = x.available.amount ?? 0;
                        break;
                    }
                }
                return Stats;
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
            }
            return null;
        }

        public override int _TimeToBet(PlaceBet BetDetails)
        { return 100 - (int)(DateTime.Now - Lastbet).TotalMilliseconds; }

        public async Task<LimboBet> PlaceLimboBet(PlaceLimboBet BetDetails)
        {
            try
            {
                decimal amount = BetDetails.Amount;
                decimal payout = BetDetails.Payout;

                /*if (amount < 10000 && (DateTime.Now - Lastbet).TotalMilliseconds < 500)
                {
                    Thread.Sleep((int)(500.0 - (DateTime.Now - Lastbet).TotalMilliseconds));
                }*/


                //string query = "mutation {" + RolName + "(amount:" + amount.ToString("0.00000000", System.Globalization.NumberFormatInfo.InvariantInfo) + ", target:" + tmpchance.ToString("0.00", System.Globalization.NumberFormatInfo.InvariantInfo) + ",condition:" + (High ? "above" : "below") + ",currency:" + CurrentCurrency.ToLower() + ") { id iid nonce currency amount payout state { ... on " + GameName + " { result target condition } } createdAt serverSeed{seedHash seed nonce} clientSeed{seed} user{balances{available{amount currency}} statistic{game bets wins losses amount profit currency}}}}";
                //var primediceRoll = GQLClient.SendMutationAsync<dynamic>(new GraphQLRequest { Query = query }).Result;
                GraphqlRequestPayload betresult = new GraphqlRequestPayload
                {
                    operationName = "LimboBet",
                    query =
                        "mutation LimboBet($amount:Float! $multiplierTarget:Float! $currency:CurrencyEnum! $identifier:String!){limboBet(amount:$amount currency:$currency multiplierTarget:$multiplierTarget identifier:$identifier){...CasinoBet state{...CasinoGameLimbo}}}fragment CasinoBet on CasinoBet{id active payoutMultiplier amountMultiplier amount payout updatedAt currency game nonce user{id name balances{available{currency amount}}activeServerSeed{seedHash seed nonce}activeClientSeed{seed}}}fragment CasinoGameLimbo on CasinoGameLimbo{result multiplierTarget}",
                    variables =
                        new
                        {
                            amount = amount,
                            multiplierTarget = payout,
                            currency = base.CurrentCurrency.ToLower(),
                            identifier = this.Random.RandomString(21)
                        }
                };
                var response = await Client.PostAsync(
                    URLInUse + URL,
                    new StringContent(JsonSerializer.Serialize(betresult), Encoding.UTF8, "application/json"));
                var responsestring = await response.Content.ReadAsStringAsync();
                Payload ResponsePayload = System.Text.Json.JsonSerializer.Deserialize<Payload>(responsestring);
                if (ResponsePayload.errors != null && ResponsePayload.errors.Length > 0)
                {
                    string error = ResponsePayload.errors[0].message;
                    ErrorType errorType = ErrorType.Unknown;

                    if (error == ("Number too small."))
                    {
                        errorType = ErrorType.InvalidBet;
                    }
                    else if (error.StartsWith("Maximum bet exceeded"))
                    {
                        errorType = ErrorType.InvalidBet;
                    }
                    else if (error.StartsWith("You do not have enough balance to do that."))
                    {
                        errorType = ErrorType.BalanceTooLow;
                    }

                    callError(error, false, errorType);
                    return null;
                }
                StakeLimboBet tmp = ResponsePayload.data.limboBet;


                Lastbet = DateTime.Now;
                try
                {
                    lastupdate = DateTime.Now;
                    /*foreach (Statistic x in tmp.user?.statistic)
                    {
                        if (x.currency.ToLower() == CurrentCurrency.ToLower() && x.game == StatGameName)
                        {*/
                    LimboBet tmpbet = tmp.ToBet(LimboSettings.Edge);
                    tmpbet.IsWin = tmpbet.GetWin(LimboSettings);
                    this.Stats.Bets++;
                    ;
                    this.Stats.Wins += tmpbet.IsWin ? 1 : 0;
                    ;
                    this.Stats.Losses += tmpbet.IsWin ? 0 : 1;
                    ;
                    this.Stats.Profit += tmpbet.Profit;
                    this.Stats.Wagered += tmpbet.TotalAmount;

                    /*}
                }*/
                    /*foreach (Balance x in tmp.user.balances)
                    {
                        if (x.available.currency.ToLower() == CurrentCurrency.ToLower())
                        {*/
                    this.Stats.Balance += tmpbet.Profit;
                    /*break;
                }
            }*/


                    tmpbet.Guid = BetDetails.GUID;
                    callBetFinished(tmpbet);
                    retrycount = 0;
                    return tmpbet;
                }
                catch (Exception e)
                {
                    _logger?.LogError(e.ToString());
                    callNotify(
                        "Some kind of error happened. I don't really know graphql, so your guess as to what went wrong is as good as mine.");
                }
            }
            catch (Exception e2)
            {
                callNotify("Error occured while trying to bet, retrying in 30 seconds. Probably.");
                _logger?.LogError(e2.ToString());
            }
            return null;
        }

        protected override async Task<bool> _Bank(decimal Amount)
        {
            try
            {
                GraphqlRequestPayload payload = new GraphqlRequestPayload
                {
                    query =
                        "mutation CreateVaultDeposit($currency: CurrencyEnum!, $amount: Float!) {\n  createVaultDeposit(currency: $currency, amount: $amount) {\n    id\n    amount\n    currency\n    user {\n      id\n      balances {\n        available {\n          amount\n          currency\n          __typename\n        }\n        vault {\n          amount\n          currency\n          __typename\n        }\n        __typename\n      }\n      __typename\n    }\n    __typename\n  }\n}\n",
                    variables = new { currency = CurrentCurrency.ToLower(), amount = Amount }
                };
                var response = await Client.PostAsync(
                    URLInUse + URL,
                    new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"));
                var responsestring = await response.Content.ReadAsStringAsync();
                Payload ResponsePayload = System.Text.Json.JsonSerializer.Deserialize<Payload>(responsestring);
                if (ResponsePayload.errors != null && ResponsePayload.errors.Length > 0)
                {
                    callError("An error occured while trying to bank your funds: ", false, ErrorType.Bank);
                    _logger.LogError(string.Join(Environment.NewLine, ResponsePayload.errors.Select(x => x.ToString())));
                    await UpdateStats();
                    callBankFinished(false, string.Join(Environment.NewLine, ResponsePayload.errors.Select(x => x.ToString())));
                    return false;
                }
                else
                {
                    Stats.Balance = ResponsePayload.data.createVaultDeposit.user.balances
                            .FirstOrDefault(x => x.available.currency.ToLower() == CurrentCurrency.ToLower())
                            .available.amount ??
                        0;
                    callStatsUpdated(Stats);
                    callBankFinished(true, "");
                }
                return true;
            }
            catch (Exception ex)
            {
                callError("An error occured while trying to bank your funds.", false, ErrorType.Bank);
                _logger?.LogError(ex.ToString());
            }
            return false;
        }

        /// <summary>
        /// Gets the server seed a bet was made with. The site only gives it out once the seed is no longer in use.
        /// </summary>
        protected override async Task<string> _GetSeed(string BetID)
        {
            try
            {
                var found = await PostJson(URL, new GraphqlRequestPayload
                {
                    operationName = "BetSeed",
                    query = "query BetSeed($betId: String) { bet(betId: $betId) { id bet { ... on CasinoBet { id serverSeed { seedHash seed } } } } }",
                    variables = new { betId = BetID }
                });
                JsonElement? seed = found.Get("data")?.Get("bet")?.Get("bet")?.Get("serverSeed");
                if (seed?.GetText("seed") is string revealed && revealed != "")
                    return revealed;
                string hash = seed?.GetText("seedHash") ?? throw new StakeApiException($"The site has no server seed for bet {BetID}.");

                JsonElement details = await Graphql(
                    "serverSeedByHash",
                    "query serverSeedByHash($hash: String!) { serverSeedByHash(hash: $hash) { id seed active } }",
                    new { hash },
                    "serverSeedByHash");
                if (details.GetText("seed") is string server && server != "")
                    return server;
                throw new StakeApiException(details.GetBool("active") == true
                    ? "The server seed of this bet is still in use. Reset your seed to reveal it."
                    : "The site did not reveal the server seed of this bet.");
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                callError(e is StakeApiException ? e.Message : "An error occured while trying to get the server seed.", false, ErrorType.Other);
            }
            return null;
        }

        protected override async Task<bool> _SendTip(string Username, decimal Amount)
        {
            bool submitted = false;
            try
            {
                string name = Username?.Trim();
                if (string.IsNullOrEmpty(name) || Amount <= 0)
                    throw new StakeApiException("A tip needs a username and an amount.");
                string currency = CurrentCurrency.ToLower();

                JsonElement? users = (await PostJson(URL, new GraphqlRequestPayload
                {
                    operationName = "SendTipMeta",
                    query = "query SendTipMeta($name: String) { user(name: $name) { id name } self: user { id hasTfaEnabled } }",
                    variables = new { name }
                })).Get("data");
                JsonElement recipient = users?.Get("user") ?? throw new StakeApiException($"There is no user called {name}.");
                JsonElement self = users?.Get("self") ?? throw new StakeApiException("The site did not return your account.");
                // the tip goes to an id, so make sure it belongs to the name that was asked for
                if (!string.Equals(recipient.GetText("name"), name, StringComparison.OrdinalIgnoreCase))
                    throw new StakeApiException($"There is no user called {name}.");
                if (recipient.GetText("id") == self.GetText("id"))
                    throw new StakeApiException("You cannot tip yourself.");

                // tips are announced in a chat room; the site's own form uses the first one unless another is open
                JsonElement chats = await Graphql("PublicChats", "query PublicChats { publicChats { id name } }", new { }, "publicChats");
                string chatId = chats.EnumerateArray().Select(x => x.GetText("id")).FirstOrDefault(x => x != null)
                    ?? throw new StakeApiException("The site did not return a chat room to send the tip in.");

                var variables = new Dictionary<string, object>
                {
                    ["amount"] = Amount,
                    ["chatId"] = chatId,
                    ["currency"] = currency,
                    ["userId"] = recipient.GetText("id")
                };
                await Confirm(
                    $"tip {Amount} {currency.ToUpper()} to {recipient.GetText("name")}",
                    self.GetBool("hasTfaEnabled") == true,
                    variables,
                    "SendTipEmailCode",
                    "mutation SendTipEmailCode($amount: Float!, $chatId: String!, $currency: CurrencyEnum!, $userId: String!) { sendTipEmailCode(amount: $amount, chatId: $chatId, currency: $currency, userId: $userId) }");

                submitted = true;
                JsonElement answer = await PostJson(URL, new GraphqlRequestPayload
                {
                    operationName = "SendTip",
                    query = "mutation SendTip($amount: Float!, $chatId: String!, $currency: CurrencyEnum!, $emailCode: String, $tfaToken: String, $userId: String!) { sendTip(amount: $amount, chatId: $chatId, currency: $currency, emailCode: $emailCode, tfaToken: $tfaToken, userId: $userId) { id amount currency } }",
                    variables = variables
                });
                if (answer.Get("data")?.Get("sendTip")?.GetText("id") == null)
                    throw new InvalidOperationException("The site did not confirm the tip.");
                callTipFinished(true, "");
                return true;
            }
            catch (Exception e)
            {
                string message = DescribeFailure(e, submitted, "tip");
                callError(message, false, ErrorType.Tip);
                callTipFinished(false, message);
            }
            return false;
        }

        /// <summary>
        /// Withdraws to an address. For a currency the site pays out on several chains, the address has to
        /// start with the chain, for example trx:T..., because coins sent on the wrong one are lost.
        /// </summary>
        protected override async Task<bool> _Withdraw(string Address, decimal Amount)
        {
            bool submitted = false;
            try
            {
                string address = Address?.Trim();
                if (string.IsNullOrEmpty(address) || Amount <= 0)
                    throw new StakeApiException("A withdrawal needs an address and an amount.");
                string currency = CurrentCurrency.ToLower();

                JsonElement settings = await Graphql(
                    "WithdrawalCurrencySettings",
                    "query WithdrawalCurrencySettings($currency: CryptoCurrencyEnum) { getCurrencySettings(currency: $currency) { currency chains { name } } }",
                    new { currency },
                    "getCurrencySettings");
                string[] chains = settings.EnumerateArray()
                    .Where(x => string.Equals(x.GetText("currency"), currency, StringComparison.OrdinalIgnoreCase))
                    .SelectMany(x => x.Get("chains")?.EnumerateArray().Select(chain => chain.GetText("name")) ?? Enumerable.Empty<string>())
                    .Where(x => !string.IsNullOrEmpty(x))
                    .ToArray();
                if (chains.Length == 0)
                    throw new StakeApiException($"The site does not pay out {currency.ToUpper()} to an address.");
                string chain = chains.FirstOrDefault(x => address.StartsWith(x + ":", StringComparison.OrdinalIgnoreCase));
                if (chain != null)
                    address = address.Substring(chain.Length + 1).Trim();
                else if (chains.Length == 1)
                    chain = chains[0];
                else
                    throw new StakeApiException(
                        $"{currency.ToUpper()} can be withdrawn on several chains. Put the chain in front of the address, like {chains[0]}:address. The site has {string.Join(", ", chains)}.");
                if (address == "")
                    throw new StakeApiException("A withdrawal needs an address and an amount.");

                JsonElement user = await Graphql("WithdrawalUser", "query WithdrawalUser { user { id hasTfaEnabled } }", new { }, "user");
                var variables = new Dictionary<string, object>
                {
                    ["amount"] = Amount,
                    ["address"] = address,
                    ["chain"] = chain,
                    ["currency"] = currency
                };
                await Confirm(
                    $"withdraw {Amount} {currency.ToUpper()} on {chain} to {address}",
                    user.GetBool("hasTfaEnabled") == true,
                    variables,
                    "SendWalletWithdrawalEmail",
                    "mutation SendWalletWithdrawalEmail($currency: CurrencyEnum!, $chain: CryptoChainEnum, $address: String!, $amount: Float!) { sendWalletWithdrawalEmail(currency: $currency, chain: $chain, address: $address, amount: $amount) }");

                submitted = true;
                JsonElement answer = await PostJson(URL, new GraphqlRequestPayload
                {
                    operationName = "CreateNewWithdrawal",
                    query = "mutation CreateNewWithdrawal($chain: CryptoChainEnum, $currency: CryptoCurrencyEnum!, $address: String!, $amount: Float!, $emailCode: String, $tfaToken: String) { createWithdrawal(chain: $chain, currency: $currency, address: $address, amount: $amount, emailCode: $emailCode, tfaToken: $tfaToken) { id currency amount address } }",
                    variables = variables
                });
                if (answer.Get("data")?.Get("createWithdrawal")?.GetText("id") == null)
                    throw new InvalidOperationException("The site did not confirm the withdrawal.");
                callWithdrawalFinished(true, "");
                return true;
            }
            catch (Exception e)
            {
                string message = DescribeFailure(e, submitted, "withdrawal");
                callError(message, false, ErrorType.Withdrawal);
                callWithdrawalFinished(false, message);
            }
            return false;
        }

        /// <summary>
        /// Gets the code the site wants before it moves money and adds it to the request: from the user's
        /// authenticator if they have 2FA, otherwise from an email the site sends for exactly this request.
        /// </summary>
        async Task Confirm(string action, bool hasTfa, Dictionary<string, object> variables, string emailOperation, string emailQuery)
        {
            if (OnCodeRequired == null)
                throw new StakeApiException("Stake needs a 2FA or emailed code for this, and there is nowhere to ask for one.");
            if (!hasTfa)
                await PostJson(URL, new GraphqlRequestPayload { operationName = emailOperation, query = emailQuery, variables = variables });
            string code = await CallCodeRequired(hasTfa
                ? $"Enter your Stake 2FA code to {action}"
                : $"Enter the code Stake emailed you to {action}");
            variables[hasTfa ? "tfaToken" : "emailCode"] = code ?? throw new StakeApiException("No code was entered, so nothing was sent.");
        }

        string DescribeFailure(Exception e, bool submitted, string what)
        {
            _logger?.LogError(e.ToString());
            if (e is StakeApiException)
                return e.Message;
            return submitted
                ? $"The site did not confirm the {what}. It might have gone through: check your balance before trying again."
                : $"An error occured before the {what} was sent.";
        }

        protected override async Task<SeedDetails> _ResetSeed()
        {
            try
            {
                string clientseed = GenerateNewClientSeed();
                GraphqlRequestPayload payload = new GraphqlRequestPayload
                {
                    operationName = "DiceBotRotateSeed",
                    query = "mutation DiceBotRotateSeed ($seed: String!){rotateServerSeed{ seed seedHash nonce } changeClientSeed(seed: $seed){seed}}",
                    variables = new
                    {
                        seed = clientseed
                    }
                };
                var response = await Client.PostAsync(URLInUse + URL, new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"));
                var responsestring = await response.Content.ReadAsStringAsync();
                Payload ResponsePayload = System.Text.Json.JsonSerializer.Deserialize<Payload>(responsestring);
                if (ResponsePayload.errors != null && ResponsePayload.errors.Length > 0)
                {
                    callError("An error occured while trying to reset your seet: ", false, ErrorType.ResetSeed);
                    _logger.LogError(string.Join(Environment.NewLine, ResponsePayload.errors.Select(x => x.ToString())));

                    callResetSeedFinished(false, string.Join(Environment.NewLine, ResponsePayload.errors.Select(x => x.ToString())));
                    return null;
                }
                else
                {
                    callResetSeedFinished(true, ResponsePayload.data.rotateServerSeed.seedHash);
                    return new SeedDetails(ResponsePayload.data.changeClientSeed.seed, ResponsePayload.data.rotateServerSeed.seedHash);

                }

            }
            catch (Exception ex)
            {
                callError("An error occured while trying to bank your funds.", false, ErrorType.ResetSeed);
                _logger?.LogError(ex.ToString());
            }
            return null;
        }

        protected override IGameResult _GetLucky(string ServerSeed, string ClientSeed, int Nonce, Games Game)
        {
            string msg = $"{ClientSeed}:{Nonce}:0";
            string hex = Hash.HMAC256(msg, ServerSeed).ToLowerInvariant();
            int charstouse = 2;
            decimal number = 0;
            for (int i = 0; i < 4; i++)
            {

                string s = hex.ToString().Substring(i * charstouse, charstouse);
                decimal part = ((decimal)int.Parse(s, System.Globalization.NumberStyles.HexNumber)) / (decimal)(Math.Pow(256, i + 1));
                number += part;

            }
            if (Game == Games.Dice)
            {
                decimal lucky = Math.Floor(number * 10001) / 100m;
                return new DiceResult { Roll = lucky };

            }
            if (Game == Games.Limbo)
            {

                decimal floatPoint = 1e8m / (number * 1e8m) * (100 - LimboSettings.Edge);
                decimal crashPoint = Math.Floor(floatPoint) / 100;
                return new LimboResult { Result = Math.Max(crashPoint, 1) };
            }
            return null;

        }
        protected override Task<bool> _BrowserLogin()
        {
            return _BrowserLogin(0);
        }
        protected async Task<bool> _BrowserLogin(int retry)
        {
            try
            {
                var cookies = await CallBypassRequired(URLInUse + AffiliateCode, ["session", "__cf_bm"], false, URL);
                string APIKey = cookies.Cookies.GetCookies(new Uri(URLInUse)).FirstOrDefault(x => x.Name.ToLower() == "session")?.Value;
                Client = await CreateClientAsync(new SiteClientOptions { BaseAddress = new Uri(URLInUse + URL), Cookies = cookies.Cookies });
                foreach (var x in cookies.Headers)
                {
                    try
                    {
                        if (x.Key.ToLower() == "content-type"
                            || x.Key.ToLower() == "cookie"
                            || x.Key.ToLower() == "x-operation-name"
                            || x.Key.ToLower() == "x-operation-type")
                            continue;
                        Client.DefaultHeaders.Add(x.Key, x.Value);
                    }
                    catch (Exception ex)
                    {

                    }
                }

                GraphqlRequestPayload LoginReq = new GraphqlRequestPayload
                {
                    query =
                        "query DiceBotLogin{user {activeServerSeed { seedHash seed nonce} activeClientSeed{seed} id balances{available{currency amount}} statistic {game bets wins losses betAmount profit currency}}}",
                    operationName = "DiceBotLogin"
                };

                StringContent content = new StringContent(
                    JsonSerializer.Serialize(LoginReq),
                    Encoding.UTF8,
                    "application/json");
                /*x-operation-name: GetFeatureFlagDetails
x-operation-type: query*/
                var tmprequest = new HttpRequestMessage { Method = HttpMethod.Post, RequestUri = new Uri(URLInUse + URL), Content = content, Headers = { { "x-operation-name", "DiceBotLogin" }, { "x-operation-type", "query" } } };

                var resp = await Client.SendAsync(tmprequest);
                string respostring = await resp.Content.ReadAsStringAsync();

                if (IsCloudflareChallenge(resp, respostring) && retry++ < 5)
                {
                    await CallCFCaptchaBypass(respostring);
                    await Task.Delay(Random.Next(50, 150) * retry);
                    return await _BrowserLogin(retry);
                }
                var Resp = JsonSerializer.Deserialize<Payload>(respostring);
                pdUser user = Resp.data.user;
                userid = user.id;
                if (string.IsNullOrWhiteSpace(userid))
                    callLoginFinished(false);
                else
                {
                    foreach (Statistic x in user.statistic)
                    {
                        if (x.currency.ToLower() == CurrentCurrency.ToLower() && x.game == StatGameName)
                        {
                            this.Stats.Bets = (int)x.bets;
                            this.Stats.Wins = (int)x.wins;
                            this.Stats.Losses = (int)x.losses;
                            this.Stats.Profit = x.profit ?? 0;
                            this.Stats.Wagered = x.amount ?? 0;

                            break;
                        }
                    }
                    foreach (Balance x in user.balances)
                    {
                        if (x.available.currency.ToLower() == CurrentCurrency.ToLower())
                        {
                            this.Stats.Balance = x.available.amount ?? 0;
                            break;
                        }
                    }
                    callStatsUpdated(Stats);
                    callLoginFinished(true);
                    return true;
                }
            }
            catch (WebException e)
            {
                _logger?.LogError(e.ToString());
                if (e.Response != null)
                {
                }
                callLoginFinished(false);
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                callLoginFinished(false);
            }
            return false;
        }

        public CrashConfig CrashSettings { get; set; }
        public HiLoConfig HiLoSettings { get; set; }

        const string CasinoPath = "/_api/casino/";
        // A round at the highest multipliers takes a few minutes, and the bet may first have to wait for one to end.
        static readonly TimeSpan CrashTimeout = TimeSpan.FromMinutes(10);
        static readonly TimeSpan CrashPollInterval = TimeSpan.FromSeconds(1);
        // the site takes no bets for a moment while a round starts
        static readonly TimeSpan CrashEntryTimeout = TimeSpan.FromMinutes(1);

        /// <summary>The site answered with an error instead of a result.</summary>
        class StakeApiException : Exception
        {
            public StakeApiException(string message) : base(message) { }
        }

        /// <summary>Posts json and returns the answer. Throws <see cref="StakeApiException"/> if the site reports an error.</summary>
        async Task<JsonElement> PostJson(string path, object body)
        {
            var response = await Client.PostAsync(
                URLInUse + path,
                new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"));
            string content = await response.Content.ReadAsStringAsync();
            JsonElement json;
            try
            {
                using var document = JsonDocument.Parse(content);
                json = document.RootElement.Clone();
            }
            catch (JsonException)
            {
                _logger?.LogError($"Stake: unreadable answer from {path} ({(int)response.StatusCode}): {content}");
                throw new InvalidOperationException($"The site sent an unreadable answer ({(int)response.StatusCode}).");
            }
            if (json.GetLast("errors") is JsonElement error)
                throw new StakeApiException(error.GetText("message") ?? error.ToString());
            if (!response.IsSuccessStatusCode)
                throw new StakeApiException(json.GetText("message") ?? $"The site refused the request ({(int)response.StatusCode}).");
            return json;
        }

        /// <summary>Runs a graphql operation and returns one field of its data.</summary>
        async Task<JsonElement> Graphql(string operation, string query, object variables, string field)
        {
            var json = await PostJson(URL, new GraphqlRequestPayload { operationName = operation, query = query, variables = variables });
            return json.Get("data")?.Get(field) ?? throw new StakeApiException($"The site's answer had no {field}.");
        }

        /// <summary>Calls the casino api and returns one field of its answer.</summary>
        async Task<JsonElement> Casino(string path, object body, string field)
            => (await PostJson(CasinoPath + path, body)).Get(field) ?? throw new StakeApiException($"The site's answer had no {field}.");

        static ErrorType ClassifyError(string error)
        {
            if (error.StartsWith("You do not have enough balance"))
                return ErrorType.BalanceTooLow;
            if (error.StartsWith("Number too small") || error.StartsWith("Maximum bet exceeded") || error.StartsWith("Amount too small"))
                return ErrorType.InvalidBet;
            return ErrorType.Unknown;
        }

        /// <summary>
        /// Plays one round: start from the card that gives the chosen chance, guess once, and cash out if
        /// the guess was right.
        /// </summary>
        public async Task<HiLoBet> PlaceHiLoBet(PlaceHiLoBet BetDetails)
        {
            JsonElement? round = null;
            try
            {
                int card = HiLoCards.StartCard(BetDetails.WinningRanks, BetDetails.High, HiLoSettings.EqualLoses);
                round = await Casino("hilo/bet", new
                {
                    identifier = Random.RandomString(21),
                    currency = CurrentCurrency.ToLower(),
                    amount = BetDetails.Amount,
                    startCard = new { suit = "S", rank = HiLoCards.Name(card) }
                }, "hiloBet");
                Lastbet = DateTime.Now;

                // nothing is higher than a king or lower than an ace, so from those only the same rank can win
                string guess = HiLoCards.WinningRanks(card, BetDetails.High, false) == 1 ? "equal" : BetDetails.High ? "higherEqual" : "lowerEqual";
                JsonElement guessed = await Casino("hilo/next", new { guess }, "hiloNext");
                int result = HiLoCards.Rank(guessed.Get("state")?.GetLast("rounds")?.Get("card")?.GetText("rank"));
                if (result == 0)
                    throw new StakeApiException("The site did not say which card was drawn.");

                JsonElement finished = guessed;
                if (guessed.GetBool("active") == true)
                {
                    object cashout = new { identifier = Random.RandomString(21) };
                    finished = await WithRetries(() => Casino("hilo/cashout", cashout, "hiloCashout"));
                }

                decimal amount = finished.GetNumber("amount") ?? BetDetails.Amount;
                var bet = new HiLoBet
                {
                    BetID = finished.GetText("id") ?? round.Value.GetText("id"),
                    Guid = BetDetails.GUID,
                    TotalAmount = amount,
                    Profit = (finished.GetNumber("payout") ?? 0) - amount,
                    High = BetDetails.High,
                    Chance = HiLoCards.Chance(BetDetails.WinningRanks),
                    Card = card,
                    Result = result,
                    Currency = CurrentCurrency,
                    DateValue = DateTime.Now,
                    Edge = HiLoSettings.Edge,
                    Nonce = (long)(finished.GetNumber("nonce") ?? 0),
                    ServerHash = finished.Get("serverSeed")?.GetText("seedHash"),
                    ClientSeed = finished.Get("clientSeed")?.GetText("seed")
                };
                return FinishBet(bet, HiLoSettings);
            }
            catch (StakeApiException e) when (round == null)
            {
                _logger?.LogWarning($"Stake HiLo bet refused: {e.Message}");
                callError(e.Message, false, ClassifyError(e.Message));
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                callResultUnknown(Games.HiLo, e.Message);
            }
            return null;
        }

        /// <summary>
        /// Bets on the next round with an automatic cashout, then waits for that round to crash.
        /// </summary>
        public async Task<CrashBet> PlaceCrashBet(PlaceCrashBet BetDetails)
        {
            JsonElement? placed = null;
            try
            {
                decimal cashoutAt = Math.Round(BetDetails.Payout, 2);
                DateTime entryDeadline = DateTime.UtcNow + CrashEntryTimeout;
                while (placed == null)
                {
                    try
                    {
                        placed = await Graphql(
                            "MultiplayerCrashBet",
                            "mutation MultiplayerCrashBet($amount: Float!, $currency: CurrencyEnum!, $cashoutAt: Float!) { multiplayerCrashBet(amount: $amount, currency: $currency, cashoutAt: $cashoutAt) { id gameId amount currency cashoutAt result } }",
                            new { amount = BetDetails.Amount, currency = CurrentCurrency.ToLower(), cashoutAt },
                            "multiplayerCrashBet");
                    }
                    catch (StakeApiException e) when (e.Message.StartsWith("You can't enter while the game is starting") && DateTime.UtcNow < entryDeadline)
                    {
                        // refused, so there is no bet yet and it is safe to send it again
                        await Task.Delay(CrashPollInterval);
                    }
                }
                Lastbet = DateTime.Now;
                string gameId = placed.Value.GetText("gameId") ?? throw new StakeApiException("The site did not say which round the bet is in.");

                decimal amount = placed.Value.GetNumber("amount") ?? BetDetails.Amount;
                decimal payout = placed.Value.GetNumber("cashoutAt") ?? cashoutAt;
                decimal crash = await WaitForCrash(gameId);
                var bet = new CrashBet
                {
                    BetID = placed.Value.GetText("id"),
                    Guid = BetDetails.GUID,
                    TotalAmount = amount,
                    Amount = amount,
                    Payout = payout,
                    Crash = crash,
                    Profit = crash >= payout ? amount * payout - amount : -amount,
                    Currency = CurrentCurrency,
                    DateValue = DateTime.Now,
                    Edge = CrashSettings.Edge
                };
                return FinishBet(bet, CrashSettings);
            }
            catch (StakeApiException e) when (placed == null)
            {
                _logger?.LogWarning($"Stake crash bet refused: {e.Message}");
                callError(e.Message, false, ClassifyError(e.Message));
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                callResultUnknown(Games.Crash, e.Message);
            }
            return null;
        }

        /// <summary>Asks for the round until it has crashed, and returns the multiplier it crashed at.</summary>
        async Task<decimal> WaitForCrash(string gameId)
        {
            DateTime deadline = DateTime.UtcNow + CrashTimeout;
            while (DateTime.UtcNow < deadline)
            {
                if (Client == null)
                    throw new InvalidOperationException("Disconnected before the round ended.");
                try
                {
                    JsonElement game = await Graphql(
                        "CrashGameLookup",
                        "query CrashGameLookup($gameId: String!) { crashGame(gameId: $gameId) { id status multiplier crashpoint } }",
                        new { gameId },
                        "crashGame");
                    if (game.GetText("status") is "crash" or "ended"
                        && (game.GetNumber("crashpoint") ?? game.GetNumber("multiplier")) is decimal crash)
                        return crash;
                }
                catch (Exception e)
                {
                    // the bet is placed either way, so keep asking
                    _logger?.LogWarning($"Stake: could not read crash round {gameId}: {e.Message}");
                }
                await Task.Delay(CrashPollInterval);
            }
            throw new TimeoutException("The round did not end in time.");
        }

        T FinishBet<T>(T bet, IGameConfig config) where T : Bet
        {
            bet.IsWin = bet.GetWin(config);
            AddToStats(bet);
            Stats.Balance += bet.Profit;
            callBetFinished(bet);
            retrycount = 0;
            return bet;
        }

        public async Task<RangeDiceBet> PlaceRangeDiceBet(PlaceRangeDiceBet BetDetails)
        {
            try
            {
                string condition = BetDetails.Type switch
                {
                    RangeDiceType.Out => "rollOutside",
                    RangeDiceType.Double => "rollBetweenTwo",
                    _ => "rollBetween"
                };

                decimal? target3 = BetDetails.Type == RangeDiceType.Double ? BetDetails.Min2 : (decimal?)null;
                decimal? target4 = BetDetails.Type == RangeDiceType.Double ? BetDetails.Max2 : (decimal?)null;

                GraphqlRequestPayload betresult = new GraphqlRequestPayload
                {
                    operationName = "PrimediceXBet",
                    query =
                        "mutation primedicexBet($target1:Float! $target2:Float! $target3:Float $target4:Float $condition:CasinoGamePrimediceConditionEnum! $identifier:String! $amount:Float! $currency:CurrencyEnum!){primedicexBet(target1:$target1 target2:$target2 target3:$target3 target4:$target4 condition:$condition identifier:$identifier amount:$amount currency:$currency)}{id }",
                    variables = new
                    {
                        target1 = BetDetails.Min,
                        target2 = BetDetails.Max,
                        target3,
                        target4,
                        condition,
                        identifier = this.Random.RandomString(21),
                        amount = BetDetails.Amount,
                        currency = CurrentCurrency.ToLower()
                    }
                };
                /*stakePlaceRangeBet betresult = new stakePlaceRangeBet
                {
                    amount = BetDetails.Amount,
                    condition = condition,
                    currency = CurrentCurrency.ToLower(),
                    target1 = BetDetails.Min,
                    target2 = BetDetails.Max,
                    target3 = target3,
                    target4 = target4
                };*/

                var response = await Client.PostAsync(
                    URLInUse + "/_api/graphql",
                    new StringContent(JsonSerializer.Serialize(betresult), Encoding.UTF8, "application/json"));

                var responsestring = await response.Content.ReadAsStringAsync();
                Payload ResponsePayload = JsonSerializer.Deserialize<Payload>(responsestring);

                if (ResponsePayload.errors != null && ResponsePayload.errors.Length > 0)
                {
                    string error = ResponsePayload.errors[0].message;
                    ErrorType errorType = ErrorType.Unknown;

                    if (error == ("Number too small."))
                    {
                        errorType = ErrorType.InvalidBet;
                    }
                    else if (error.StartsWith("Maximum bet exceeded"))
                    {
                        errorType = ErrorType.InvalidBet;
                    }
                    else if (error.StartsWith("Amount too small"))
                    {
                        errorType = ErrorType.InvalidBet;
                    }
                    else if (error.StartsWith("You do not have enough balance to do that."))
                    {
                        errorType = ErrorType.BalanceTooLow;
                    }

                    callError(error, false, errorType);
                    return null;
                }

                StakePrimediceXBet tmp = ResponsePayload?.data?.primediceXBet;
                if (tmp == null)
                {
                    callError(responsestring, false, ErrorType.Unknown);
                    return null;
                }

                Lastbet = DateTime.Now;
                lastupdate = DateTime.Now;

                RangeDiceBet tmpbet = tmp.ToBet();
                tmpbet.IsWin = tmpbet.GetWin(RangeDiceSettings);
                tmpbet.Guid = BetDetails.GUID;

                this.Stats.Bets++;
                this.Stats.Wins += tmpbet.IsWin ? 1 : 0;
                this.Stats.Losses += tmpbet.IsWin ? 0 : 1;
                this.Stats.Profit += tmpbet.Profit;
                this.Stats.Wagered += tmpbet.TotalAmount;
                this.Stats.Balance += tmpbet.Profit;

                callBetFinished(tmpbet);
                retrycount = 0;
                return tmpbet;
            }
            catch (Exception e)
            {
                callNotify("Error occurred while placing range dice bet.");
                _logger?.LogError(e.ToString());
            }
            return null;
        }

        public class StakeVaultDepost
        {
            public string currency { get; set; }

            public decimal amount { get; set; }

            public pdUser user { get; set; }
        }

        public class Sender
        {
            public string name { get; set; }

            public string __typename { get; set; }
        }

        public class Receiver
        {
            public string name { get; set; }

            public string __typename { get; set; }
        }

        public class _Tip
        {
            public string id { get; set; }

            public decimal amount { get; set; }

            public string currency { get; set; }

            public Sender sender { get; set; }

            public Receiver receiver { get; set; }

            public string __typename { get; set; }
        }

        public class Data2
        {
            public string message { get; set; }

            public _Tip tip { get; set; }

            public string __typename { get; set; }
        }

        public class pdSeed
        {
            public string seedHash { get; set; }

            public string seed { get; set; }

            public int nonce { get; set; }
        }

        public class pdUser
        {
            public string id { get; set; }

            public string name { get; set; }

            public List<object> roles { get; set; }

            public string __typename { get; set; }

            public Balance balance { get; set; }

            public Balance[] balances { get; set; }

            public List<Statistic> statistic { get; set; }

            public pdSeed activeSeed { get; set; }

            public pdUser User { get; set; }
        }

        public class ChatMessages
        {
            public string id { get; set; }

            public Data2 data { get; set; }

            public string createdAt { get; set; }

            public pdUser user { get; set; }

            public string __typename { get; set; }
        }

        public class Chat
        {
            public string id { get; set; }

            public string __typename { get; set; }
        }

        public class Messages
        {
            public Chat chat { get; set; }

            public string id { get; set; }

            public Data2 data { get; set; }

            public string createdAt { get; set; }

            public pdUser user { get; set; }

            public string __typename { get; set; }
        }

        public class DiceState
        {
            public double result { get; set; }

            public double target { get; set; }

            public string condition { get; set; }
        }

        public class StakeBaseBet
        {
            public string id { get; set; }

            public string iid { get; set; }

            public bool active { get; set; }

            public decimal amount { get; set; }

            public decimal payout { get; set; }

            public string createdAt { get; set; }

            public string currency { get; set; }

            public string game { get; set; }

            public int nonce { get; set; }

            public decimal payoutMultiplier { get; set; }


            public pdUser user { get; set; }

            public pdSeed serverSeed { get; set; }

            public pdSeed clientSeed { get; set; }
        }

        public class RollDice : StakeBaseBet
        {
            public RollDice primediceRoll { get; set; }

            public decimal result { get; set; }

            public string __typename { get; set; }

            public DiceState state { get; set; }

            public DiceBet ToBet(decimal maxroll)
            {
                DiceBet bet = new DiceBet
                {
                    TotalAmount = amount,
                    Chance =
                        state.condition.ToLower() == "above" ? maxroll - DoubleDecimal.FromDouble(state.target) : DoubleDecimal.FromDouble(state.target),
                    High = state.condition.ToLower() == "above",
                    Currency = currency,
                    DateValue = DateTime.Now,
                    BetID = id.ToString(),
                    Roll = DoubleDecimal.FromDouble(state.result),
                    ClientSeed = clientSeed.seed,
                    ServerHash = serverSeed.seedHash,
                    Nonce = nonce
                };

                //User tmpu = User.FindUser(bet.UserName);
                /*if (tmpu == null)
                    bet.uid = 0;
                else
                    bet.uid = (int)tmpu.Uid;*/
                bool win = (((bool)bet.High
                    ? (decimal)bet.Roll > 99.99m - (decimal)(bet.Chance)
                    : (decimal)bet.Roll < (decimal)(bet.Chance)));
                bet.Profit = win ? ((payout - amount)) : (-amount);
                return bet;
            }
        }

        public class GraphqlRequestPayload
        {
            public string operationName { get; set; }

            public string query { get; set; }

            public object variables { get; set; }

            public string identifier { get; set; }
        }

        public class Statistic
        {
            public string game { get; set; }

            public decimal? bets { get; set; }

            public decimal? wins { get; set; }

            public decimal? losses { get; set; }

            public decimal? amount { get; set; }

            public decimal? profit { get; set; }

            public string currency { get; set; }

            public string __typename { get; set; }
        }

        public class Data
        {
            public ChatMessages chatMessages { get; set; }

            public Messages messages { get; set; }

            public RollDice diceRoll { get; set; }

            public pdUser user { get; set; }

            public RollDice bet { get; set; }

            public StakeLimboBet limboBet { get; set; }

            public StakePrimediceXBet primediceXBet { get; set; }

            public StakeVaultDepost createVaultDeposit { get; set; }
            public Rotateserverseed rotateServerSeed { get; set; }
            public Changeclientseed changeClientSeed { get; set; }
        }

        public class Payload
        {
            public Data data { get; set; }

            public PDError[] errors { get; set; }
        }


        public class PDError
        {
            public string[] path { get; set; }

            public string message { get; set; }

            public string errorType { get; set; }

            public override string ToString()
            { return $"{errorType} - {message}.{Environment.NewLine}{string.Join(Environment.NewLine, path)}"; }
        }

        public class StakeLimboBet : StakeBaseBet
        {
            public StakeLimboState state { get; set; }

            public LimboBet ToBet(decimal edge)
            {
                LimboBet bet = new LimboBet
                {
                    TotalAmount = amount,
                    Payout = state.multiplierTarget,

                    Currency = currency,
                    DateValue = DateTime.Now,
                    BetID = id.ToString(),
                    Result = (decimal)state.result,
                    ClientSeed = clientSeed?.seed,
                    ServerHash = serverSeed?.seedHash,
                    Nonce = nonce
                };
                bet.IsWin = bet.Result >= state.multiplierTarget;
                bet.Profit = (bet.IsWin ? ((decimal)(base.payout - base.amount)) : ((decimal)(0.0m - base.amount)));
                return bet;
            }
        }

        public class StakeLimboState
        {
            public decimal result { get; set; }

            public decimal multiplierTarget { get; set; }
        }

        public class StakePrimediceXState
        {
            public decimal result { get; set; }
            public decimal target1 { get; set; }
            public decimal target2 { get; set; }
            public decimal? target3 { get; set; }
            public decimal? target4 { get; set; }
            public string condition { get; set; }
        }

        public class StakePrimediceXBet
        {
            public string id { get; set; }
            public bool active { get; set; }
            public string currency { get; set; }
            public decimal amount { get; set; }
            public decimal payout { get; set; }
            public decimal payoutMultiplier { get; set; }
            public decimal amountMultiplier { get; set; }
            public StakePrimediceXState state { get; set; }
            public pdUser user { get; set; }

            public RangeDiceBet ToBet()
            {
                RangeDiceType type = state.condition switch
                {
                    "rollOutside" => RangeDiceType.Out,
                    "rollBetweenTwo" => RangeDiceType.Double,
                    _ => RangeDiceType.In
                };

                RangeDiceBet bet = new RangeDiceBet
                {
                    TotalAmount = amount,
                    Currency = currency,
                    DateValue = DateTime.Now,
                    BetID = id,
                    Roll = state.result,
                    Type = type,
                    Min = state.target1,
                    Max = state.target2,
                    Min2 = state.target3 ?? 0m,
                    Max2 = state.target4 ?? 0m
                };
                bet.IsWin = payoutMultiplier > 1m;
                bet.Profit = bet.IsWin ? payout - amount : -amount;
                return bet;
            }
        }

        public class StakePrimediceXResponse
        {
            public StakePrimediceXBet primediceXBet { get; set; }
        }

        public class RootObject
        {
            public string type { get; set; }

            public string id { get; set; }

            public Payload payload { get; set; }
        }

        public class Role
        {
            public string name { get; set; }

            public string __typename { get; set; }
        }

        public class Balance
        {
            public Available available { get; set; }

            public string __typename { get; set; }
        }

        public class Available
        {
            public decimal? amount { get; set; }

            public string currency { get; set; }

            public string __typename { get; set; }
        }


        public class stakePlaceRangeBet
        {
            public decimal target1 { get; set; }
            public decimal target2 { get; set; }
            public decimal? target3 { get; set; }
            public decimal? target4 { get; set; }
            public string condition { get; set; }
            public string identifier { get; set; }
            public decimal amount { get; set; }
            public string currency { get; set; }
        }

    }
}


