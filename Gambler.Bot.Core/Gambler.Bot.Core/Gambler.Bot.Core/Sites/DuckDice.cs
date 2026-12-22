using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.RangeDice;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Helpers;
using Gambler.Bot.Core.Sites.Classes;
using Gambler.Bot.Core.SiteClient;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Reflection.Metadata;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using static Gambler.Bot.Core.Sites.Bitvest;
using static Gambler.Bot.Core.Sites.NitrogenSports;
using System.Collections.Generic;
using System.Linq.Expressions;

namespace Gambler.Bot.Core.Sites
{
    public class DuckDice : BaseSite, iDice, iRangeDice
    {
        string accesstoken = "";
        DateTime LastSeedReset = new DateTime();
        public bool ispd = false;
        string username = "";
        long uid = 0;
        DateTime lastupdate = new DateTime();
        public static string[] cCurrencies = new string[] { "USDT", "BTC", "LTC", "TRX", "DECOY", "DOGE", "XRP", "ETH", "XLM",
            "BCH","BNB","SHIB","USDC","ADA","DASH","SOL","ATOM","ETC","XMR","BTTC","POL","ZEC","DOT","RVN","LINK",
            "TUSD","AVAX","NEAR","ZEN","AAVE","ENA","UNI","GRAM","FDUSD","TRUMP","WBTC","PEPE","XAUT","USDE","PUMP","USD1",
            "INR","PKR","USD","VND","GHS","KZT","BDT","ARS",
        "CAD","UZS","CLP","IDR","KES","MXN","MYR","NGN","THB"};
        string apiversion = "1.1.1";
        QuackSeed currentseed = null;

        public DiceConfig DiceSettings { get; set; }
        public RangeDiceConfig RangeDiceSettings { get; set; }
        // mode name -> (isTle, hash, symbol the bonus is tied to or null)
        Dictionary<string, (bool, string, string)> balances = new Dictionary<string, (bool, string, string)>();

        // The bot API has no endpoint for bonus/TLE balances; the only source is user.balance in a bet
        // response. Remember the last balance seen per mode+currency so switching modes shows it.
        Dictionary<string, decimal> modeBalances = new Dictionary<string, decimal>();
        string ModeBalanceKey() => $"{SelectedGameMode}|{CurrentCurrency?.ToLowerInvariant()}";

        (bool, string, string) CurrentModeInfo()
        {
            if (SelectedGameMode != null && balances.TryGetValue(SelectedGameMode, out var info))
                return info;
            return (false, null, null);
        }

        protected override void GameModeChanged()
        {
            // A wagering bonus is tied to one currency: switch to it so bets and balance use that coin.
            var info = CurrentModeInfo();
            if (!string.IsNullOrWhiteSpace(info.Item3))
            {
                var symbol = Currencies.FirstOrDefault(x => x.Equals(info.Item3, StringComparison.OrdinalIgnoreCase)) ?? info.Item3;
                if (!symbol.Equals(CurrentCurrency, StringComparison.OrdinalIgnoreCase))
                    CurrentCurrency = symbol;
            }
        }

        public DuckDice(ILogger logger) : base(logger)
        {
            StaticLoginParams = new LoginParameter[] { new LoginParameter("API Key", true, true, false, true) };
            //this.MaxRoll = 99.99m;
            this.SiteAbbreviation = "DD";
            this.SiteName = "DuckDice";
            this.SiteURL = "https://duckdice.io/?c=53ea652da4";
            this.Mirrors.Add("https://duckdice.io");
            this.Mirrors.Add("https://duckdice.me");
            this.Mirrors.Add("https://duckdice.net");
            //this.GameModes.Add("Faucet");
            AffiliateCode = "?c=53ea652da4";
            this.Stats = new SiteStats();
            this.TipUsingName = true;
            this.AutoInvest = false;
            this.AutoWithdraw = false;
            AutoBank = true;
            this.CanChangeSeed = true;
            this.CanChat = false;
            this.CanGetSeed = false;
            this.CanRegister = false;
            this.CanSetClientSeed = false;
            this.CanTip = false;
            this.CanVerify = true;
            this.Currencies = cCurrencies;
            SupportedGames = new Games[] { Games.Dice, Games.RangeDice };
            CurrentCurrency = "btc";
            this.DiceBetURL = "https://duckdice.io/Bets/{0}";
            //this.Edge = 1m;
            DiceSettings = new DiceConfig() { Edge = 1, MaxRoll = 99.99m };
            RangeDiceSettings = new RangeDiceConfig() { Edge = 1, MaxRoll = 99.99m, SupportsDouble = false };
            NonceBased = true;
            SupportsBrowserLogin = false;
            balances["Normal"] = (false, null, null);
        }

        void GetBalanceThread()
        {

            while (ispd)
            {
                if (accesstoken != "" && ((DateTime.Now - lastupdate).TotalSeconds > 60 || ForceUpdateStats))
                {
                    lastupdate = DateTime.Now;
                    UpdateStats();

                }
                Thread.Sleep(1000);
            }

        }
        public override void SetProxy(ProxyDetails ProxyInfo)
        {
            throw new NotImplementedException();
        }

        protected override void _Disconnect()
        {
            ispd = false;
        }

        protected override async Task<bool> _Login(LoginParamValue[] LoginParams)
        {
            try
            {
                accesstoken = LoginParams[0].Value;


                var cookies = await CallBypassRequired(URLInUse + AffiliateCode, ["__cf_bm"]);
                var authcookie = cookies.Cookies.GetCookies(new Uri(URLInUse)).FirstOrDefault(x => x.Name == "_at");
                if (authcookie != null)
                {
                    authcookie.Expired = true;
                }
                Client = await CreateClientAsync(new SiteClientOptions { BaseAddress = new Uri(URLInUse + "/api/"), Cookies = cookies.Cookies });
                foreach (var x in cookies.Headers)
                {
                    try
                    {
                        if (x.Key.ToLower() == "content-type"
                            || x.Key.ToLower() == "cookie"
                            || x.Key.ToLower() == "authorization"
                            )
                            continue;
                        Client.DefaultHeaders.Add(x.Key, x.Value);
                    }
                    catch (Exception ex)
                    {

                    }
                }

                var EmitResponse = await Client.GetAsync("bot/user-info" + (string.IsNullOrWhiteSpace(accesstoken) ? "" : "?api_key=" + accesstoken));
                var sEmitResponse = await EmitResponse.Content.ReadAsStringAsync();
                int retriees = 0;
                while (!EmitResponse.IsSuccessStatusCode && retriees++ < 5)
                {
                    await CallCFCaptchaBypass(sEmitResponse);
                    await Task.Delay(Random.Next(50, 150) * retriees);
                    EmitResponse = await Client.GetAsync("bot/user-info"  + (string.IsNullOrWhiteSpace(accesstoken) ? "" : "?api_key=" + accesstoken));
                    sEmitResponse = await EmitResponse.Content.ReadAsStringAsync();
                }

                if (EmitResponse.IsSuccessStatusCode)
                {
                    QuackUserInfo balance = JsonSerializer.Deserialize<QuackUserInfo>(sEmitResponse);
                    /* var jdoc = JsonDocument.Parse(sEmitResponse);
                     var balancesnode = jdoc.RootElement.GetProperty("user").GetProperty("balances");
                     List<string> balanceTyps = new List<string>();
                     foreach (var x in balancesnode.EnumerateObject())
                     {
                         balanceTyps.Add(x.Name);
                     }*/
                    // Rebuild on every login so re-logins don't hit duplicate keys and expired bonuses drop off.
                    balances.Clear();
                    balances["Normal"] = (false, null, null);
                    foreach (var x in balance.wageringBonuses ?? Array.Empty<QuackWageringbonus>())
                    {
                        if (x.status == "active" && !string.IsNullOrWhiteSpace(x.name))
                        {
                            balances[x.name] = (false, x.hash, x.symbol);
                        }
                    }
                    foreach (var x in balance.tle ?? Array.Empty<QuackTle>())
                    {
                        if (x.status == "active" && !string.IsNullOrWhiteSpace(x.name))
                        {
                            balances[x.name] = (true, x.hash, null);
                        }
                    }
                    this.GameModes.RemoveAll(x => !balances.ContainsKey(x));
                    foreach(var x in balances.Keys)
                    {
                        if (!this.GameModes.Contains(x))
                        {
                            this.GameModes.Add(x);
                        }
                    }
                    if (!balances.ContainsKey(SelectedGameMode))
                        SelectedGameMode = "Normal";
                   
                    sEmitResponse = await Client.GetStringAsync("bot/stats/" + CurrentCurrency + (string.IsNullOrWhiteSpace(accesstoken) ? "" : "?api_key=" + accesstoken));
                    QuackStatsDetails _Stats = JsonSerializer.Deserialize<QuackStatsDetails>(sEmitResponse);
                    /*sEmitResponse = await Client.GetStringAsync("randomize" + (string.IsNullOrWhiteSpace(accesstoken)?"": "?api_key=" + accesstoken));
                    currentseed = JsonSerializer.Deserialize<QuackSeed>(sEmitResponse).current;*/
                    if (balance != null && _Stats != null)
                    {
                        if (this.SelectedGameMode == "Normal")
                        {
                            Stats.Balance = decimal.Parse(balance.balances.FirstOrDefault(x=>x.currency.ToLower() == CurrentCurrency.ToLower())?.main, System.Globalization.NumberFormatInfo.InvariantInfo);
                        }
                        /*else
                        {
                            Stats.Balance = decimal.Parse(balance.user.balances.faucet, System.Globalization.NumberFormatInfo.InvariantInfo);
                        }*/
                        //Stats.Balance = decimal.Parse(balance.user.balances.main, System.Globalization.NumberFormatInfo.InvariantInfo);
                        Stats.Profit = decimal.Parse(_Stats.profit, System.Globalization.NumberFormatInfo.InvariantInfo);
                        Stats.Wagered = decimal.Parse(_Stats.volume, System.Globalization.NumberFormatInfo.InvariantInfo);
                        Stats.Bets = _Stats.bets;
                        Stats.Wins = _Stats.wins;
                        Stats.Losses = _Stats.bets - _Stats.wins;


                        ispd = true;
                        lastupdate = DateTime.Now;
                        new Thread(new ThreadStart(GetBalanceThread)).Start();
                        callLoginFinished(true);
                        return true;
                    }
                }
                else
                {
                    string url = $"{URLInUse}/api/load/{CurrentCurrency}?api_key={accesstoken}";
                    string result = await ExecJS($"let response = await fetch(\"{url}\");let data = await response.json();return data;");

                    string response = await EmitResponse.Content.ReadAsStringAsync();
                    callLoginFinished(false);
                    return false;
                }
            }
            catch (Exception e)
            {
                callLoginFinished(false);
                return false;
            }
            callLoginFinished(false);
            return false;
        }

        protected override async Task<bool> _BrowserLogin()
        {
            try
            {
                 var cookies = await CallBypassRequired(URLInUse + "/dice" + AffiliateCode, ["_at", "__cf_bm"], false, "/api/load/bets");
                 //accesstoken = cookies.Cookies.GetCookies(new Uri(URLInUse)).FirstOrDefault(x=>x.Name=="_at")?.Value;
                 Client = await CreateClientAsync(new SiteClientOptions { BaseAddress = new Uri(URLInUse + "/api/"), Cookies = cookies.Cookies });

                 foreach (var x in cookies.Headers)
                 {
                     try
                     {
                         if (x.Key.ToLower() == "content-type" || x.Key.ToLower() == "cookie" || x.Key.ToLower() == "accept" || x.Key.ToLower() == "sentry-trace")
                             continue;
                         Client.DefaultHeaders.Add(x.Key, x.Value);
                     }
                     catch (Exception ex)
                     {

                     }
                 }/*
                   
                   */
                 Client.DefaultHeaders.Add("sec-fetch-dest", "empty");
                 Client.DefaultHeaders.Add("sec-fetch-mode", "cors");
                 Client.DefaultHeaders.Add("sec-fetch-site", "same-origin");
                 //Client.DefaultHeaders.Add("content-type", "application/json");
                var tmprequest = new HttpRequestMessage
                {
                    Method = HttpMethod.Post,
                    RequestUri = new Uri(URLInUse + "/load/" + CurrentCurrency.ToLower()),
                    Headers = { }
                };
                var EmitResponse = await Client.SendAsync(tmprequest);
                string sEmitResponse = await EmitResponse.Content.ReadAsStringAsync();
                int retriees = 0;
                while (!EmitResponse.IsSuccessStatusCode && retriees++ < 5)
                {
                    await CallCFCaptchaBypass(sEmitResponse);
                    await Task.Delay(Random.Next(50, 150) * retriees);
                    EmitResponse = await Client.GetAsync("load/" + CurrentCurrency);
                    sEmitResponse = await EmitResponse.Content.ReadAsStringAsync();
                }

                if (EmitResponse.IsSuccessStatusCode)
                {
                    Quackbalance balance = JsonSerializer.Deserialize<Quackbalance>(sEmitResponse);
                    sEmitResponse = await Client.GetStringAsync("stat/" + CurrentCurrency);
                    QuackStatsDetails _Stats = JsonSerializer.Deserialize<QuackStatsDetails>(sEmitResponse);
                    sEmitResponse = await Client.GetStringAsync("randomize");
                    currentseed = JsonSerializer.Deserialize<QuackSeed>(sEmitResponse).current;
                    if (balance != null && _Stats != null)
                    {
                        if (this.SelectedGameMode == "Normal")
                        {
                            Stats.Balance = decimal.Parse(balance.user.balances.main, System.Globalization.NumberFormatInfo.InvariantInfo);
                        }
                        else
                        {
                            Stats.Balance = decimal.Parse(balance.user.balances.faucet, System.Globalization.NumberFormatInfo.InvariantInfo);
                        }
                        Stats.Balance = decimal.Parse(balance.user.balances.main, System.Globalization.NumberFormatInfo.InvariantInfo);
                        Stats.Profit = decimal.Parse(_Stats.profit, System.Globalization.NumberFormatInfo.InvariantInfo);
                        Stats.Wagered = decimal.Parse(_Stats.volume, System.Globalization.NumberFormatInfo.InvariantInfo);
                        Stats.Bets = _Stats.bets;
                        Stats.Wins = _Stats.wins;
                        Stats.Losses = _Stats.bets - _Stats.wins;


                        ispd = true;
                        lastupdate = DateTime.Now;
                        new Thread(new ThreadStart(GetBalanceThread)).Start();
                        callLoginFinished(true);
                        return true;
                    }
                }
                else
                {
                    /*
                     *async function fetchAsync (url) {
  let response = await fetch(url);
  let data = await response.json();
  return data;
}
                     * 
                     */
                    string url = $"{URLInUse}/api/load/{CurrentCurrency}";
                    string result = await ExecJS($"let response = await fetch(\"{url}\");let data = await response.json();return data;");
                    string response = await EmitResponse.Content.ReadAsStringAsync();
                    callLoginFinished(false);
                    return false;
                }
            }
            catch (Exception e)
            {
                callLoginFinished(false);
                return false;
            }
            callLoginFinished(false);
            return false;
        }

        protected override async Task<SiteStats> _UpdateStats()
        {
            try
            {

                string sEmitResponse = await Client.GetStringAsync("load/" + CurrentCurrency + (string.IsNullOrWhiteSpace(accesstoken) ? "" : "?api_key=" + accesstoken));
                Quackbalance balance = JsonSerializer.Deserialize<Quackbalance>(sEmitResponse);
                if (this.SelectedGameMode == "Normal")
                {
                    Stats.Balance = decimal.Parse(balance.user.balances.main, System.Globalization.NumberFormatInfo.InvariantInfo);

                }
                else if (modeBalances.TryGetValue(ModeBalanceKey(), out var modeBalance))
                {
                    // Bonus/TLE balances aren't available from the API outside of bet responses.
                    Stats.Balance = modeBalance;
                }
                sEmitResponse = await Client.GetStringAsync("stat/" + CurrentCurrency + (string.IsNullOrWhiteSpace(accesstoken) ? "" : "?api_key=" + accesstoken));
                QuackStatsDetails _Stats = JsonSerializer.Deserialize<QuackStatsDetails>(sEmitResponse);
                Stats.Profit = decimal.Parse(_Stats.profit, System.Globalization.NumberFormatInfo.InvariantInfo);
                Stats.Wagered = decimal.Parse(_Stats.volume, System.Globalization.NumberFormatInfo.InvariantInfo);
                Stats.Bets = _Stats.bets;
                Stats.Wins = _Stats.wins;
                Stats.Losses = _Stats.bets - _Stats.wins;
                return Stats;
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
            }
            return null;
        }

        public async Task<DiceBet> PlaceDiceBet(PlaceDiceBet BetDetails)
        {

            decimal amount = BetDetails.Amount;
            decimal chance = BetDetails.Chance;
            bool High = BetDetails.High;
            var mode = CurrentModeInfo();
            duckPlaceBet tmpBet = new duckPlaceBet {
                amount= amount.ToString("0.00000000", System.Globalization.NumberFormatInfo.InvariantInfo),
                symbol=CurrentCurrency,
                chance= chance.ToString("0.00", System.Globalization.NumberFormatInfo.InvariantInfo),
                isHigh = High,
                tleHash = mode.Item1 ? mode.Item2 : default,
                userWageringBonusHash = mode.Item1 ? default : mode.Item2
            };
            StringContent Content = new StringContent(JsonSerializer.Serialize(tmpBet), Encoding.UTF8, "application/json");
            try
            {
                var response = await Client.PostAsync("play" + (string.IsNullOrWhiteSpace(accesstoken) ? "" : "?api_key=" + accesstoken), Content);
                string sEmitResponse = await response.Content.ReadAsStringAsync();
                QuackBet newbet = JsonSerializer.Deserialize<QuackBet>(sEmitResponse);
                if (newbet.error != null || newbet.errors != null)
                {
                    ErrorType type = ErrorType.Unknown;
                    string msg = newbet.error;

                    if (newbet.error != null)
                    {
                        if (newbet.error == "You have insufficient balance.")
                            type = ErrorType.BalanceTooLow;
                        else if (newbet.error.StartsWith("The minimum bet is"))
                            type = ErrorType.BetTooLow;
                    }
                    else
                    {
                        if (newbet.errors?.chance?.FirstOrDefault(x => x.StartsWith("The chance may not be greater than")) != null)
                        {
                            type = ErrorType.InvalidBet;
                            msg = newbet.errors.chance.FirstOrDefault();

                        }
                    }

                    callError(msg, false, type);
                    return null;
                }
                DiceBet tmp = new DiceBet
                {
                    TotalAmount = decimal.Parse(newbet.bet.betAmount, System.Globalization.NumberFormatInfo.InvariantInfo),
                    Chance = newbet.bet.chance,
                    //ClientSeed = currentseed.clientSeed,
                    Currency = CurrentCurrency,
                    DateValue = DateTime.Now,
                    High = High,
                    //Nonce = currentseed.nonce++,
                    Profit = decimal.Parse(newbet.bet.profit, System.Globalization.NumberFormatInfo.InvariantInfo),
                    Roll = newbet.bet.number / 100,
                    //ServerHash = currentseed.serverSeedHash,
                    BetID = newbet.bet.hash,
                    Guid = BetDetails.GUID
                };
                lastupdate = DateTime.Now;
                Stats.Profit = decimal.Parse(newbet.user.profit, System.Globalization.NumberFormatInfo.InvariantInfo);
                Stats.Wagered = decimal.Parse(newbet.user.volume, System.Globalization.NumberFormatInfo.InvariantInfo);
                Stats.Balance = decimal.Parse(newbet.user.balance, System.Globalization.NumberFormatInfo.InvariantInfo);
                Stats.Wins = newbet.user.wins;
                Stats.Bets = newbet.user.bets;
                Stats.Losses = newbet.user.bets - newbet.user.wins;
                modeBalances[ModeBalanceKey()] = Stats.Balance;
                callBetFinished(tmp);
                return tmp;
            }
            catch (Exception e)
            {
                callError("There was an error placing your bet.", false, ErrorType.Unknown);
                _logger?.LogError(e.ToString());
            }
            return null;
        }

        protected override async Task<SeedDetails> _ResetSeed()
        {
            try
            {
                var seed = GenerateNewClientSeed();
                StringContent Content = new StringContent(string.Format(System.Globalization.NumberFormatInfo.InvariantInfo, "{{\"clientSeed\":\"{0}\"}}", seed), Encoding.UTF8, "application/json");
                var response = await Client.PostAsync("randomize" + (string.IsNullOrWhiteSpace(accesstoken) ? "" : "?api_key=" + accesstoken), Content);
                string sresponse = await response.Content.ReadAsStringAsync();
                var responseseed = JsonSerializer.Deserialize<QuackSeed>(sresponse);
                currentseed = responseseed.current;
                return new SeedDetails
                {
                    Nonce = 0,
                    ServerHash = currentseed.serverSeedHash,
                    ClientSeed = seed
                };

            }
            catch (Exception e)
            {
                _logger.LogError(e.ToString());
                return null;
            }
        }

        protected override async Task<bool> _Bank(decimal Amount)
        {
            QuackBank bnk = new QuackBank { amount = Amount, symbol = CurrentCurrency.ToUpper() };
            StringContent Content = new StringContent(JsonSerializer.Serialize(bnk), Encoding.UTF8, "application/json");
            try
            {
                var response = await Client.PostAsync("bank/deposit" + (string.IsNullOrWhiteSpace(accesstoken) ? "" : "?api_key=" + accesstoken), Content);
                string sEmitResponse = await response.Content.ReadAsStringAsync();
                if (response.IsSuccessStatusCode)
                {
                    QuackBankResponse resp = JsonSerializer.Deserialize<QuackBankResponse>(sEmitResponse);
                    Stats.Balance = decimal.Parse(resp.balance, System.Globalization.NumberFormatInfo.InvariantInfo);
                    callStatsUpdated(Stats);
                    callBankFinished(true, "");
                    return true;
                }
                else
                {
                    callError(sEmitResponse, false, ErrorType.Bank);
                    callBankFinished(false, "");
                    return false;
                }

            }
            catch (Exception e)
            {
                _logger.LogError(e.ToString());
                callError("Failed to bank funds.", false, ErrorType.Bank);
            }
            return false;
        }

        protected override IGameResult _GetLucky(string ServerSeed, string ClientSeed, int Nonce, Games Game)
        {
            string hex = Hash.SHA512(ServerSeed + ClientSeed + Nonce.ToString());
            int charstouse = 5;
            for (int i = 0; i < hex.Length; i += charstouse)
            {

                string s = hex.ToString().Substring(i, charstouse);

                decimal lucky = int.Parse(s, System.Globalization.NumberStyles.HexNumber);
                if (lucky < 1000000)
                {
                    decimal tmp = (lucky % 10000) / 100m;
                    return new DiceResult { Roll = tmp };
                }
            }
            return null;
        }

        public async Task<RangeDiceBet> PlaceRangeDiceBet(PlaceRangeDiceBet BetDetails)
        {
            decimal amount = BetDetails.Amount;
            var mode = CurrentModeInfo();
            duckPlaceRangeBet placebet = new duckPlaceRangeBet
            { amount = BetDetails.Amount.ToString("0.00000000", System.Globalization.NumberFormatInfo.InvariantInfo),
                isIn = BetDetails.Type == RangeDiceType.In, symbol = CurrentCurrency,
                tleHash = mode.Item1 ? mode.Item2:default,
                userWageringBonusHash = mode.Item1 ? default: mode.Item2
            };
            placebet.range = new int[] { (int)(BetDetails.Min * 100), (int)(BetDetails.Max * 100) };
            StringContent Content = new StringContent(JsonSerializer.Serialize(placebet), Encoding.UTF8, "application/json");
            try
            {
                var response = await Client.PostAsync("range-dice/play" + (string.IsNullOrWhiteSpace(accesstoken) ? "" : "?api_key=" + accesstoken), Content);
                string sEmitResponse = await response.Content.ReadAsStringAsync();
                QuakRangeBetResponse newbet = JsonSerializer.Deserialize<QuakRangeBetResponse>(sEmitResponse);
                if (newbet.error != null || newbet.errors != null)
                {
                    ErrorType type = ErrorType.Unknown;
                    string msg = newbet.error;

                    if (newbet.error != null)
                    {
                        if (newbet.error == "You have insufficient balance.")
                            type = ErrorType.BalanceTooLow;
                        else if (newbet.error.StartsWith("The minimum bet is"))
                            type = ErrorType.BetTooLow;
                    }
                    else
                    {
                        if (newbet.errors?.chance?.FirstOrDefault(x => x.StartsWith("The chance may not be greater than")) != null)
                        {
                            type = ErrorType.InvalidBet;
                            msg = newbet.errors.chance.FirstOrDefault();

                        }
                    }

                    callError(msg, false, type);
                    return null;
                }
                var range = newbet.bet.choiceOption.Split(",");
                RangeDiceBet tmp = new RangeDiceBet
                {
                    TotalAmount = decimal.Parse(newbet.bet.betAmount, System.Globalization.NumberFormatInfo.InvariantInfo),
                    //Chance = newbet.bet.chance,
                    //ClientSeed = currentseed.clientSeed,
                     Date = newbet.bet.createdAt,
                      Edge = RangeDiceSettings.Edge, 
                       Min = int.Parse(range[0])/100m,
                       Max = int.Parse(range[1]) / 100m,
                        Nonce = newbet.bet.nonce,
                          Type = BetDetails.Type,
                           
                    Currency = CurrentCurrency,
                    DateValue = DateTime.Now,
                    //High = High,
                    //Nonce = currentseed.nonce++,
                    Profit = decimal.Parse(newbet.bet.profit, System.Globalization.NumberFormatInfo.InvariantInfo),
                    Roll = newbet.bet.number / 100m,
                    //ServerHash = currentseed.serverSeedHash,
                    BetID = newbet.bet.hash,
                    Guid = BetDetails.GUID
                };
                tmp.IsWin = tmp.GetWin(RangeDiceSettings);
                lastupdate = DateTime.Now;
                Stats.Profit = decimal.Parse(newbet.user.profit, System.Globalization.NumberFormatInfo.InvariantInfo);
                Stats.Wagered = decimal.Parse(newbet.user.volume, System.Globalization.NumberFormatInfo.InvariantInfo);
                Stats.Balance = decimal.Parse(newbet.user.balance, System.Globalization.NumberFormatInfo.InvariantInfo);
                Stats.Wins = newbet.user.wins;
                Stats.Bets = newbet.user.bets;
                Stats.Losses = newbet.user.bets - newbet.user.wins;
                modeBalances[ModeBalanceKey()] = Stats.Balance;
                callBetFinished(tmp);
                return tmp;
            }
            catch (Exception e)
            {
                callError("There was an error placing your bet.", false, ErrorType.Unknown);
                _logger?.LogError(e.ToString());
            }
            return null;
        }

        public class QuackLogin
        {
            public string token { get; set; }
        }

        public class QuackErrors
        {
            public string[] chance { get; set; }

        }
        public class QuackStats
        {

            public QuackStats user { get; set; }
            public string hash { get; set; }
            public string username { get; set; }
            public string balance { get; set; }
            public QuackStats session { get; set; }
            public int bets { get; set; }
            public int wins { get; set; }
            public string volume { get; set; }
            public string profit { get; set; }
            public Absolutelevel absoluteLevel { get; set; }

        }
        public class QuackStatsDetails
        {
            public int bets { get; set; }
            public int wins { get; set; }
            public string profit { get; set; }
            public string volume { get; set; }
        }
        public class QuackBet
        {
            public string error { get; set; }
            public QuackErrors errors { get; set; }
            public QuackBet bet { get; set; }
            public QuackStats user { get; set; }
            public string hash { get; set; }
            public string symbol { get; set; }
            public bool result { get; set; }
            public bool isHigh { get; set; }
            public decimal number { get; set; }
            public decimal threshold { get; set; }
            public decimal chance { get; set; }
            public decimal payout { get; set; }
            public string betAmount { get; set; }
            public string winAmount { get; set; }
            public string profit { get; set; }
            public long nonce { get; set; }

        }
        public class QuackSeed
        {
            public QuackSeed current { get; set; }
            public string clientSeed { get; set; }
            public long nonce { get; set; }
            public string serverSeedHash { get; set; }
        }
        public class QuackWithdraw
        {
            public string error { get; set; }

        }


        public class Quackbalance
        {
            public QuackUser user { get; set; }
            public QuackBet[] bets { get; set; }
        }

        public class QuackUser
        {
            public Balances balances { get; set; }
            public object[] presets { get; set; }
            public string hash { get; set; }
            public string username { get; set; }
        }

        public class Balances
        {
            public string main { get; set; }
            public string faucet { get; set; }
        }
        public class QuackUserInfo
        {
            public string hash { get; set; }
            public string username { get; set; }
            public int createdAt { get; set; }
            public string campaign { get; set; }
            public string affiliate { get; set; }
            public QuackLastdeposit lastDeposit { get; set; }
            public QuackWagered[] wagered { get; set; }
            public QuackBalance[] balances { get; set; }
            public QuackWageringbonus[] wageringBonuses { get; set; }
            public QuackTle[] tle { get; set; }
        }

        public class QuackLastdeposit
        {
            public int createdAt { get; set; }
            public string currency { get; set; }
            public string amount { get; set; }
        }

        public class QuackWagered
        {
            public string currency { get; set; }
            public string amount { get; set; }
        }

        public class QuackBalance
        {
            public string currency { get; set; }
            public string main { get; set; }
        }

        public class QuackWageringbonus
        {
            public string name { get; set; }
            public string type { get; set; }
            public string hash { get; set; }
            public string status { get; set; }
            public string symbol { get; set; }
            public string margin { get; set; }
        }

        public class QuackTle
        {
            public string hash { get; set; }
            public string name { get; set; }
            public string status { get; set; }
        }
        public class QuackBank
        {
            public decimal amount { get; set; }
            public string symbol { get; set; }
        }
        public class QuackBankResponse
        {
            public string amount { get; set; }
            public string symbol { get; set; }
            public string balance { get; set; }
            public string bankBalance { get; set; }
        }

        public class duckPlaceRangeBet
        {
            public string amount { get; set; }
            public string symbol { get; set; }
            public bool isIn { get; set; }
            public int[] range { get; set; }
            public object tleHash { get; set; }
            public object userWageringBonusHash { get; set; }
        }
        public class duckPlaceBet
        {
            public string amount { get; set; }
            public string symbol { get; set; }
            public bool isHigh { get; set; }
            public string chance { get; set; }
            public object tleHash { get; set; }
            public object userWageringBonusHash { get; set; }
        }

        public class QuakRangeBetResponse
        {

            public string error { get; set; }
            public QuackErrors errors { get; set; }
            public QuakRangeBet bet { get; set; }
            public bool isJackpot { get; set; }
            public object jackpotStatus { get; set; }
            public object jackpot { get; set; }
            public QuackStats user { get; set; }
            public object context { get; set; }
        }

        public class QuakRangeBet
        {
            public string hash { get; set; }
            public string symbol { get; set; }
            public int nonce { get; set; }
            public bool result { get; set; }
            public string choice { get; set; }
            public string choiceOption { get; set; }
            public decimal number { get; set; }
            public decimal chance { get; set; }
            public decimal payout { get; set; }
            public string betAmount { get; set; }
            public string winAmount { get; set; }
            public string profit { get; set; }
            public int created { get; set; }
            public string gameMode { get; set; }
            public object tle { get; set; }
            public object mined { get; set; }
            public Game game { get; set; }
            public decimal createdAt { get; set; }
            public bool isJackpot { get; set; }
            public QuackStats user { get; set; }
        }

        public class Game
        {
            public string name { get; set; }
            public string slug { get; set; }
        }

        

        public class Absolutelevel
        {
            public decimal level { get; set; }
            public decimal xp { get; set; }
            public decimal xpNext { get; set; }
            public decimal xpPrev { get; set; }
            public string levelRank { get; set; }
        }



    }
}
