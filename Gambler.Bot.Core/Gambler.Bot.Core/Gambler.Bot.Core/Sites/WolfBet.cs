using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Games;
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
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using static Gambler.Bot.Core.Sites.Bitvest;

namespace Gambler.Bot.Core.Sites
{
    public class WolfBet : BaseSite, iDice, iLimbo, iRangeDice, iHiLo
    {
        string accesstoken = "";
        public bool ispd = false;
        DateTime lastupdate = new DateTime();

        public DiceConfig DiceSettings { get; set; }
        public LimboConfig LimboSettings { get; set; }
        public RangeDiceConfig RangeDiceSettings { get; set; }
        public HiLoConfig HiLoSettings { get; set; }

        public WolfBet(ILogger logger) : base(logger)
        {

            configure();
        }

        void configure()
        {
            StaticLoginParams = new LoginParameter[] { new LoginParameter("API Key", false, true, false, false) };
            //this.MaxRoll = 99.99m;
            this.SiteAbbreviation = "WB";
            this.SiteName = "Wolfbet";
            this.SiteURL = "https://Wolfbet.com?c=gamblerbot";
            this.Mirrors.Add("https://Wolfbet.com");
            AffiliateCode = "?c=gamblerbot";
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
            this.CanVerify = false;
            this.Currencies = new string[] { "ada","avax","bch","bnb","bonk","btc","cro","dai","doge","dot","etc","eth","floki","link","ltc",
            "matic","near","optim","pepe","shib","sol","sushi","ton","trx","uni","usdt","xlm","xmr","xrp","zec"};
            SupportedGames = new Games[] { Games.Dice, Games.Limbo, Games.RangeDice, Games.HiLo };
            this.CurrentCurrency = "btc";
            this.DiceBetURL = "https://Wolfbet.com?c=Seuntjie/{0}";
            //this.Edge = 1;
            DiceSettings = new DiceConfig() { Edge = 1, MaxRoll = 99.99m };

            RangeDiceSettings = new RangeDiceConfig() { Edge = 1, MaxRoll = 99.99m, SupportsDouble = true };
            LimboSettings = new LimboConfig { Edge = 1, MaxPayout = 1000000m };
            HiLoSettings = new HiLoConfig { Edge = 1 };
            NonceBased = true;

        }


        public override void SetProxy(ProxyDetails ProxyInfo)
        {

        }

        protected override void _Disconnect()
        {
            this.ispd = false;
        }

        protected override async Task<bool> _Login(LoginParamValue[] LoginParams)
        {

            Client = await CreateClientAsync(new SiteClientOptions { BaseAddress = new Uri(URLInUse + "/api/v1/") });
            Client.DefaultHeaders.Add("UserAgent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/79.0.3945.117 Safari/537.36");
            Client.DefaultHeaders.Add("Origin", URLInUse);
            Client.DefaultHeaders.Add("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,image/webp,image/apng,*/*;q=0.8,application/signed-exchange;v=b3;q=0.9");
            try
            {
                string Password = LoginParams.First(m => m.Param?.Name?.ToLower() == "api key").Value;
                if (Password != null)
                {
                    Client.DefaultHeaders.Add("authorization", "Bearer " + Password);
                }
                string sEmitResponse = await Client.GetStringAsync("user/balances");
                try
                {
                    WolfBetProfile tmpProfile = JsonSerializer.Deserialize<WolfBetProfile>(sEmitResponse);
                    if (tmpProfile.balances != null)
                    {
                        //set balance here
                        foreach (Balance x in tmpProfile.balances)
                        {
                            if (x.currency.ToLower() == CurrentCurrency.ToLower())
                            {
                                Stats.Balance = decimal.Parse(x.amount, System.Globalization.NumberFormatInfo.InvariantInfo);
                            }
                        }
                        //get stats
                        //set stats
                        sEmitResponse = await Client.GetStringAsync("user/stats/bets");
                        WolfBetStats tmpStats = JsonSerializer.Deserialize<WolfBetStats>(sEmitResponse);
                        SetStats(tmpStats);
                        ispd = true;
                        lastupdate = DateTime.Now;
                        new Thread(new ThreadStart(GetBalanceThread)).Start();
                        this.callLoginFinished(true);
                        return true;
                    }
                }
                catch (Exception e)
                {
                    _logger?.LogError(e.ToString());
                    _logger?.LogInformation(sEmitResponse);
                    callError(sEmitResponse, false, ErrorType.Unknown);
                    callNotify("Error: " + sEmitResponse);

                }
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());

            }
            this.callLoginFinished(false);
            return false;
        }

        void GetBalanceThread()
        {
            while (ispd)
            {
                try
                {
                    if (((DateTime.Now - lastupdate).TotalSeconds > 30 || ForceUpdateStats))
                    {
                        lastupdate = DateTime.Now;
                        ForceUpdateStats = false;
                        UpdateStats();
                    }
                }
                catch (Exception e)
                {
                    _logger?.LogError(e.ToString());
                }
                Thread.Sleep(100);
            }
        }
        protected override async Task<SiteStats> _UpdateStats()
        {
            try
            {
                string sEmitResponse = await Client.GetStringAsync("user/balances");
                WolfBetProfile tmpProfile = JsonSerializer.Deserialize<WolfBetProfile>(sEmitResponse);
                if (tmpProfile.user != null)
                {
                    //set balance here
                    foreach (Balance x in tmpProfile.user.balances)
                    {
                        if (x.currency.ToLower() == CurrentCurrency.ToLower())
                        {
                            Stats.Balance = decimal.Parse(x.amount, System.Globalization.NumberFormatInfo.InvariantInfo);
                        }
                    }
                    //get stats
                    //set stats
                    sEmitResponse = await Client.GetStringAsync("user/stats/bets");
                    WolfBetStats tmpStats = JsonSerializer.Deserialize<WolfBetStats>(sEmitResponse);
                    return SetStats(tmpStats);
                }
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
            }
            return null;
        }

        public async Task<DiceBet> PlaceDiceBet(PlaceDiceBet BetDetails)
        {
            try
            {

                decimal tmpchance = Math.Round(BetDetails.Chance, 2);
                WolfPlaceDiceBet tmp = new WolfPlaceDiceBet
                {
                    amount = BetDetails.Amount.ToString("0.00000000", System.Globalization.NumberFormatInfo.InvariantInfo),
                    currency = CurrentCurrency,
                    rule = BetDetails.High ? "over" : "under",
                    multiplier = ((100m - DiceSettings.Edge) / tmpchance).ToString("0.####", System.Globalization.NumberFormatInfo.InvariantInfo),
                    bet_value = (BetDetails.High ? DiceSettings.MaxRoll - tmpchance : tmpchance).ToString("0.##", System.Globalization.NumberFormatInfo.InvariantInfo)
                };
                string LoginString = JsonSerializer.Serialize(tmp);
                HttpContent cont = new StringContent(LoginString);
                cont.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
                HttpResponseMessage resp2 = await Client.PostAsync("bet/place", cont);

                string sEmitResponse = resp2.Content.ReadAsStringAsync().Result;
                if (!resp2.IsSuccessStatusCode)
                {

                }

                try
                {
                    WolfDiceBetResult result = JsonSerializer.Deserialize<WolfDiceBetResult>(sEmitResponse);
                    if (result.bet != null)
                    {
                        DiceBet tmpRsult = new DiceBet()
                        {

                            TotalAmount = decimal.Parse(result.bet.amount, System.Globalization.NumberFormatInfo.InvariantInfo),
                            Chance = BetDetails.High ? DiceSettings.MaxRoll - decimal.Parse(result.bet.bet_value, System.Globalization.NumberFormatInfo.InvariantInfo) : decimal.Parse(result.bet.bet_value, System.Globalization.NumberFormatInfo.InvariantInfo),
                            ClientSeed = result.bet.user_seed,
                            DateValue = DateTime.Now,
                            Currency = CurrentCurrency,
                            Guid = BetDetails.GUID,
                            Nonce = result.bet.nonce,
                            BetID = result.bet.hash,
                            High = BetDetails.High,
                            Roll = decimal.Parse(result.bet.result_value, System.Globalization.NumberFormatInfo.InvariantInfo),
                            Profit = decimal.Parse(result.bet.profit, System.Globalization.NumberFormatInfo.InvariantInfo),
                            ServerHash = result.bet.server_seed_hashed
                        };
                        Stats.Bets++;
                        bool Win = (((bool)BetDetails.High ? tmpRsult.Roll > (decimal)DiceSettings.MaxRoll - (decimal)(tmpRsult.Chance) : (decimal)tmpRsult.Roll < (decimal)(tmpRsult.Chance)));
                        if (Win)
                            Stats.Wins++;
                        else Stats.Losses++;
                        Stats.Wagered += tmpRsult.TotalAmount;
                        Stats.Profit += tmpRsult.Profit;
                        Stats.Balance = decimal.Parse(result.userBalance.amount, CultureInfo.InvariantCulture);

                        callBetFinished(tmpRsult);
                        return tmpRsult;
                    }
                    else
                    {
                        _logger.LogError(sEmitResponse, -1);
                    }
                }
                catch (Exception e)
                {
                    _logger.LogError(e.ToString(), -1);
                    _logger.LogDebug(sEmitResponse, -1);
                }
            }
            catch (Exception e)
            {
                _logger.LogError(e.ToString(), -1);
            }
            return null;
        }
        SiteStats SetStats(WolfBetStats Stats)
        {
            try
            {
                PropertyInfo tmp = typeof(wolfDice).GetProperty(CurrentCurrency.ToLower());
                if (tmp != null)
                {
                    WBStat stat = tmp.GetValue(Stats.dice) as WBStat;
                    if (stat != null)
                    {
                        this.Stats.Bets = int.Parse(stat.total_bets);
                        this.Stats.Wins = int.Parse(stat.win);
                        this.Stats.Losses = int.Parse(stat.lose);
                        this.Stats.Wagered = decimal.Parse(stat.waggered, System.Globalization.NumberFormatInfo.InvariantInfo);
                        this.Stats.Profit = decimal.Parse(stat.profit, System.Globalization.NumberFormatInfo.InvariantInfo);

                    }
                }

            }
            catch
            {
                this.Stats.Bets = 0;
                this.Stats.Wins = 0;
                this.Stats.Losses = 0;
                this.Stats.Wagered = 0;
                this.Stats.Profit = 0;

            }
            return this.Stats;
        }

        public async Task<LimboBet> PlaceLimboBet(PlaceLimboBet bet)
        {
            try
            {


                WolfPlaceLimboBet tmp = new WolfPlaceLimboBet
                {
                    amount = bet.Amount.ToString("0.00000000", System.Globalization.NumberFormatInfo.InvariantInfo),
                    currency = CurrentCurrency,
                    multiplier = bet.Payout.ToString("0.00", System.Globalization.NumberFormatInfo.InvariantInfo)
                };
                string LoginString = JsonSerializer.Serialize(tmp);
                HttpContent cont = new StringContent(LoginString);
                cont.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
                HttpResponseMessage resp2 = await Client.PostAsync("/api/v2/limbo/manual/play", cont);

                string sEmitResponse = resp2.Content.ReadAsStringAsync().Result;
                if (!resp2.IsSuccessStatusCode)
                {

                }

                try
                {
                    WolfLimboBetResult result = JsonSerializer.Deserialize<WolfLimboBetResult>(sEmitResponse);
                    if (result.bet != null)
                    {
                        LimboBet tmpRsult = new LimboBet()
                        {

                            TotalAmount = decimal.Parse(result.bet.amount, System.Globalization.NumberFormatInfo.InvariantInfo),

                            ClientSeed = result.bet.user_seed,
                            DateValue = DateTime.Now,
                            Currency = CurrentCurrency,
                            Guid = bet.GUID,
                            Nonce = result.bet.nonce,
                            BetID = result.bet.hash,
                            Payout = decimal.Parse(result.bet.multiplier, System.Globalization.NumberFormatInfo.InvariantInfo),
                            Result = decimal.Parse(result.bet.result_value, System.Globalization.NumberFormatInfo.InvariantInfo),
                            Profit = decimal.Parse(result.bet.profit, System.Globalization.NumberFormatInfo.InvariantInfo),
                            ServerHash = result.bet.server_seed_hashed
                        };
                        Stats.Bets++;
                        tmpRsult.IsWin = tmpRsult.Result >= decimal.Parse(result.bet.multiplier, System.Globalization.NumberFormatInfo.InvariantInfo);
                        if (tmpRsult.IsWin)
                            Stats.Wins++;
                        else Stats.Losses++;
                        Stats.Wagered += tmpRsult.TotalAmount;
                        Stats.Profit += tmpRsult.Profit;
                        Stats.Balance = decimal.Parse(result.userBalance.amount, CultureInfo.InvariantCulture);

                        callBetFinished(tmpRsult);
                        return tmpRsult;
                    }
                    else
                    {
                        _logger.LogError(sEmitResponse, -1);
                    }
                }
                catch (Exception e)
                {
                    _logger.LogError(e.ToString(), -1);
                    _logger.LogDebug(sEmitResponse, -1);
                }
            }
            catch (Exception e)
            {
                _logger.LogError(e.ToString(), -1);
            }
            return null;
        }

        // The site numbers cards 0 to 51: four suits of 13, ace first.
        const int WolfHiLoLost = 0;

        /// <summary>The site answered with an error instead of a bet.</summary>
        class WolfApiException : Exception
        {
            public WolfApiException(string message) : base(message) { }
        }

        /// <summary>The site's answer to a high/low request. Throws <see cref="WolfApiException"/> if it holds no bet.</summary>
        static async Task<JsonElement> ReadHiLo(Task<HttpResponseMessage> request)
        {
            HttpResponseMessage response = await request;
            string content = await response.Content.ReadAsStringAsync();
            JsonElement json;
            try
            {
                using var document = JsonDocument.Parse(content);
                json = document.RootElement.Clone();
            }
            catch (JsonException)
            {
                throw new InvalidOperationException($"The site sent an unreadable answer ({(int)response.StatusCode}).");
            }
            if (json.Get("bet")?.ValueKind == JsonValueKind.Object)
                return json;
            string message = json.Get("error")?.GetText("message") ?? json.GetText("error") ?? json.GetText("message") ?? json.GetText("errors");
            throw new WolfApiException(message ?? $"The site refused the bet ({(int)response.StatusCode}).");
        }

        Task<JsonElement> PlayHiLo(string rule, int card, decimal amount, decimal chance, int guesses)
        {
            var body = new
            {
                rule,
                bet_value = card - 1, // a diamond; only the rank matters
                currency = CurrentCurrency,
                amount = amount.ToString("0.00000000", CultureInfo.InvariantCulture),
                win_chance = Math.Round(chance, 2),
                multiplier = chance > 0 ? Math.Round((100m - HiLoSettings.Edge) / chance, 4) : 0,
                sub_nonce = guesses
            };
            return ReadHiLo(Client.PostAsync("user/hilo/play", new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json")));
        }

        /// <summary>
        /// Plays one round: start from the card that gives the chosen chance, guess once, and cash out if
        /// the guess was right.
        /// </summary>
        public async Task<HiLoBet> PlaceHiLoBet(PlaceHiLoBet BetDetails)
        {
            bool started = false;
            try
            {
                int card = HiLoCards.StartCard(BetDetails.WinningRanks, BetDetails.High, HiLoSettings.EqualLoses);
                decimal chance = HiLoCards.Chance(BetDetails.WinningRanks);
                await PlayHiLo("start", card, BetDetails.Amount, 0, 0);
                started = true;

                JsonElement answer = await PlayHiLo(BetDetails.High ? "high" : "low", card, BetDetails.Amount, chance, 0);
                JsonElement round = answer.Get("bet").Value;
                if (round.GetLast("bets")?.GetNumber("result_value") is not decimal drawn)
                    throw new WolfApiException("The site did not say which card was drawn.");
                bool lost = round.GetNumber("status") == WolfHiLoLost;
                if (!lost)
                {
                    answer = await WithRetries(() => ReadHiLo(Client.GetAsync("user/hilo/finish")));
                    round = answer.Get("bet").Value;
                }

                decimal amount = round.GetNumber("amount") ?? BetDetails.Amount;
                var bet = new HiLoBet
                {
                    BetID = round.GetText("hash"),
                    Guid = BetDetails.GUID,
                    TotalAmount = amount,
                    Profit = lost ? -amount : round.GetNumber("profit") ?? throw new WolfApiException("The site did not say what the bet won."),
                    High = BetDetails.High,
                    Chance = chance,
                    Card = card,
                    Result = (int)drawn % HiLoCards.Ranks + 1,
                    Currency = CurrentCurrency,
                    DateValue = DateTime.Now,
                    Edge = HiLoSettings.Edge,
                    Nonce = (long)(round.GetNumber("nonce") ?? 0),
                    ClientSeed = round.GetText("user_seed"),
                    ServerHash = round.GetText("server_seed_hashed")
                };
                bet.IsWin = bet.GetWin(HiLoSettings);
                AddToStats(bet);
                Stats.Balance = answer.Get("userBalance")?.GetNumber("amount") ?? Stats.Balance + bet.Profit;
                callBetFinished(bet);
                return bet;
            }
            catch (WolfApiException e) when (!started)
            {
                _logger?.LogWarning($"WolfBet HiLo bet refused: {e.Message}");
                string message = e.Message.ToLowerInvariant();
                callError(e.Message, false, message.Contains("balance") || message.Contains("insufficient") ? ErrorType.BalanceTooLow : ErrorType.Unknown);
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                callResultUnknown(Games.HiLo, e.Message);
            }
            return null;
        }

        public override string GenerateNewClientSeed()
        {
            const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
            return new string(Enumerable.Range(0, 20).Select(_ => chars[Random.Next(0, chars.Length)]).ToArray());
        }

        protected override async Task<string> _SetClientSeed(string ClientSeed)
        {
            // resetting the server seed without choosing a client seed keeps the current one
            if (string.IsNullOrEmpty(ClientSeed))
                return null;
            // the site's own rules
            if (!System.Text.RegularExpressions.Regex.IsMatch(ClientSeed, @"\A[A-Za-z0-9_-]{10,64}\z"))
            {
                callError("A WolfBet client seed is 10 to 64 letters, digits, - or _.", false, ErrorType.ResetSeed);
                return null;
            }
            try
            {
                var response = await Client.PostAsync(
                    "user/seed/refresh",
                    new StringContent(JsonSerializer.Serialize(new { client_seed = ClientSeed }), Encoding.UTF8, "application/json"));
                string content = await response.Content.ReadAsStringAsync();
                string seed = null;
                try
                {
                    using var document = JsonDocument.Parse(content);
                    seed = document.RootElement.GetText("seed");
                }
                catch (JsonException) { }
                if (response.IsSuccessStatusCode && !string.IsNullOrEmpty(seed))
                    return seed;
                _logger?.LogError($"WolfBet: client seed not changed ({(int)response.StatusCode}): {content}");
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
            }
            callError("The site did not change the client seed.", false, ErrorType.ResetSeed);
            return null;
        }

        protected override async Task<SeedDetails> _ResetSeed()
        {
            var response = await Client.GetAsync("game/seed/refresh");
            string Resuult = await response.Content.ReadAsStringAsync();

            Resuult = await response.Content.ReadAsStringAsync();
            try
            {
                Game tmp = JsonSerializer.Deserialize<Game>(Resuult);
                if (tmp != null)
                {
                    SeedDetails tmpSeed = new SeedDetails();

                    callResetSeedFinished(true, "");
                    return tmpSeed;
                }
            }
            catch (Exception e)
            {
                _logger.LogError(e.ToString());
                callResetSeedFinished(false, e.ToString());
            }
            return null;
        }

        protected override IGameResult _GetLucky(string ServerSeed, string ClientSeed, int Nonce, Games Game)
        {

            if (Game == Games.Dice)
            {
                string msg = ClientSeed + "_" + Nonce.ToString();
                int charstouse = 5;
                string hex = Hash.HMAC256(msg, ServerSeed);
                for (int i = 0; i < hex.Length; i += charstouse)
                {

                    string s = hex.ToString().Substring(i, charstouse);

                    decimal lucky = int.Parse(s, System.Globalization.NumberStyles.HexNumber);
                    if (lucky < 1000000)
                        return new DiceResult { Roll = lucky % 10000 / 100m };
                }
            }
            else if (Game == Games.Limbo)
            {
                string msg = $"{ClientSeed}_{Nonce}_0";

                string hex = Hash.HMAC256(ServerSeed, msg);
                int charstouse = 2;
                decimal number = 0;
                for (int i = 0; i < 4; i++)
                {

                    string s = hex.ToString().Substring(i * charstouse, charstouse);
                    decimal part = Math.Round(((decimal)int.Parse(s, System.Globalization.NumberStyles.HexNumber)) / (decimal)(Math.Pow(256, i + 1)), 10);
                    number += part;

                }
                number = number * 1e8m;
                decimal normalizedFloat = Math.Max(number, 0.01m);
                decimal floatPoint = 1e8m / normalizedFloat * (1 - LimboSettings.Edge / 100m);
                decimal clampedFloatPoint = Math.Min(floatPoint, 9900000);
                decimal crashPoint = Math.Floor(clampedFloatPoint * 100) / 100;
                return new LimboResult { Result = Math.Max(crashPoint, 1) };

            }
            return null;
        }

        protected override Task<bool> _BrowserLogin()
        {
            throw new NotImplementedException();
        }

        public async Task<RangeDiceBet> PlaceRangeDiceBet(PlaceRangeDiceBet BetDetails)
        {
            try
            {

                string rule = "between";
                WolfPlaceRangeDiceBet tmp = new WolfPlaceRangeDiceBet
                {
                    currency = CurrentCurrency,
                    game = "dice",
                    amount = BetDetails.Amount.ToString("0.00000000", NumberFormatInfo.InvariantInfo),
                    bet_value_first = BetDetails.Min.ToString("0.##", NumberFormatInfo.InvariantInfo),
                    bet_value_second = BetDetails.Max.ToString("0.##", NumberFormatInfo.InvariantInfo),
                    bet_value_third = BetDetails.Min2.ToString("0.##", NumberFormatInfo.InvariantInfo),
                    bet_value_fourth = BetDetails.Max2.ToString("0.##", NumberFormatInfo.InvariantInfo),
                    auto = 1
                };

                switch (BetDetails.Type)
                {
                    case RangeDiceType.In:
                        tmp.multiplier = ((100 - RangeDiceSettings.Edge) / (BetDetails.Max -0.01m- BetDetails.Min)).ToString("n4", NumberFormatInfo.InvariantInfo);
                        tmp.rule = "between";
                        break;
                    case RangeDiceType.Out:
                        tmp.multiplier = ((100 - RangeDiceSettings.Edge) / (RangeDiceSettings.MaxRoll - BetDetails.Max + BetDetails.Min)).ToString("n4", NumberFormatInfo.InvariantInfo); ;
                        tmp.rule = "outside";
                        break;
                    case RangeDiceType.Double:
                        tmp.multiplier = ((100 - RangeDiceSettings.Edge) / ((BetDetails.Max - BetDetails.Min) + (BetDetails.Max2 - BetDetails.Min2) - 0.02m)).ToString("n4", NumberFormatInfo.InvariantInfo);
                        tmp.rule = "two_ranges";

                        break;
                }

                string loginString = JsonSerializer.Serialize(tmp);
                HttpContent cont = new StringContent(loginString);
                cont.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");

                HttpResponseMessage resp2 = await Client.PostAsync($"{URLInUse}/api/v2/range-dice/manual/play", cont);

                string sEmitResponse = resp2.Content.ReadAsStringAsync().Result;
                if (!resp2.IsSuccessStatusCode)
                {

                }

                try
                {
                    var result = JsonSerializer.Deserialize<WolfRangeBetResult>(sEmitResponse);
                    if (result.bet != null)
                    {
                        RangeDiceBet tmpRsult = new RangeDiceBet()
                        {
                            TotalAmount = decimal.Parse(result.bet.amount, NumberStyles.Any, NumberFormatInfo.InvariantInfo),
                            Type = BetDetails.Type,
                            Min = decimal.Parse(result.bet.bet_value_first, NumberStyles.Any, NumberFormatInfo.InvariantInfo),
                            Max = decimal.Parse(result.bet.bet_value_second, NumberStyles.Any, NumberFormatInfo.InvariantInfo),
                            
                            ClientSeed = result.bet.user_seed,
                            DateValue = DateTime.Now,
                            Currency = CurrentCurrency,
                            Guid = BetDetails.GUID,
                            Nonce = result.bet.nonce,
                            BetID = result.bet.hash,
                            Roll = decimal.Parse(result.bet.result_value, NumberStyles.Any, NumberFormatInfo.InvariantInfo),
                            Profit = decimal.Parse(result.bet.profit, NumberStyles.Any, NumberFormatInfo.InvariantInfo),
                            ServerHash = result.bet.server_seed_hashed
                        };
                        if (result.bet.bet_value_third != null)
                        {
                            tmpRsult.Min2 = decimal.Parse(result.bet.bet_value_third, NumberStyles.Any, NumberFormatInfo.InvariantInfo);
                            tmpRsult.Max2 = decimal.Parse(result.bet.bet_value_fourth, NumberStyles.Any, NumberFormatInfo.InvariantInfo);
                        }
                        bool win = BetDetails.Type switch
                        {
                            RangeDiceType.Out => tmpRsult.Roll < tmpRsult.Min || tmpRsult.Roll > tmpRsult.Max,
                            RangeDiceType.Double => (tmpRsult.Roll > tmpRsult.Min && tmpRsult.Roll < tmpRsult.Max) || (tmpRsult.Roll > tmpRsult.Min2 && tmpRsult.Roll < tmpRsult.Max2),
                            _ => tmpRsult.Roll > tmpRsult.Min && tmpRsult.Roll < tmpRsult.Max
                        };

                        tmpRsult.IsWin = win;
                        Stats.Bets++;
                        if (win)
                            Stats.Wins++;
                        else
                            Stats.Losses++;
                        Stats.Wagered += tmpRsult.TotalAmount;
                        Stats.Profit += tmpRsult.Profit;

                        if (result.userBalance?.amount != null && decimal.TryParse(result.userBalance.amount, NumberStyles.Any, NumberFormatInfo.InvariantInfo, out decimal balance))
                        {
                            Stats.Balance = balance;
                        }

                        callBetFinished(tmpRsult);
                        return tmpRsult;
                    }
                    else
                    {
                        _logger.LogError(sEmitResponse, -1);
                    }
                }
                catch (Exception e)
                {
                    _logger.LogError(e.ToString(), -1);
                    _logger.LogDebug(sEmitResponse, -1);
                }
            }
            catch (Exception e)
            {
                _logger.LogError(e.ToString(), -1);
            }
            return null;
        }

        public class WolfBetLogin
        {
            public string access_token { get; set; }
            public string token_type { get; set; }
            public string expires_in { get; set; }
        }
        public class Preferences
        {
            public bool public_total_profit { get; set; }
            public bool public_total_wagered { get; set; }
            public bool public_bets { get; set; }
        }

        public class Balance
        {
            public string amount { get; set; }
            public string currency { get; set; }
            public string withdraw_fee { get; set; }
            public string withdraw_minimum_amount { get; set; }
            public bool payment_id_required { get; set; }
        }

        public class Game2
        {
            public string name { get; set; }
        }

        public class Game
        {
            public string server_seed_hashed { get; set; }
            public Game2 game { get; set; }
        }

        public class User
        {
            public string login { get; set; }
            public string email { get; set; }
            public bool two_factor_authentication { get; set; }
            public bool has_email_to_verify { get; set; }
            public string last_nonce { get; set; }
            public string seed { get; set; }
            public string channel { get; set; }
            public string joined { get; set; }

            public List<Balance> balances { get; set; }
            public List<Game> games { get; set; }
        }



        public class History
        {
            public string amount { get; set; }
            public string currency { get; set; }
            public int step { get; set; }
            public long published_at { get; set; }
        }

        public class Values
        {
            public string btc { get; set; }
            public string eth { get; set; }
            public string ltc { get; set; }
            public string doge { get; set; }
            public string trx { get; set; }
            public string bch { get; set; }
        }

        public class Next
        {
            public decimal step { get; set; }
            public Values values { get; set; }
        }

        public class DailyStreak
        {
            public List<History> history { get; set; }
            public Next next { get; set; }
        }

        public class WolfBetProfile
        {
            public User user { get; set; }
            public List<Balance> balances { get; set; }

        }
        public class WBStat
        {
            public string total_bets { get; set; }
            public string win { get; set; }
            public string lose { get; set; }
            public string waggered { get; set; }
            public string currency { get; set; }
            public string profit { get; set; }
        }

        public class wolfDice
        {
            public WBStat doge { get; set; }
            public WBStat btc { get; set; }
            public WBStat eth { get; set; }
            public WBStat ltc { get; set; }
            public WBStat trx { get; set; }
            public WBStat bch { get; set; }
        }

        public class WolfBetStats
        {
            public wolfDice dice { get; set; }
        }

        public class WolfPlaceBet
        {
            public string currency { get; set; }
            public string amount { get; set; }
            public string game { get; set; }
            public int auto { get; set; } = 1;
        }

        public class WolfPlaceRangeDiceBet : WolfPlaceBet
        {
            public WolfPlaceRangeDiceBet() 
            {
                game = "dice";
            }

            public string bet_value_first { get; set; }
            public string bet_value_second { get; set; }
            public string bet_value_third { get; set; }
            public string bet_value_fourth { get; set; }
            public string rule { get; set; }
            public string multiplier { get; set; }

        }

        public class WolfPlaceDiceBet : WolfPlaceBet
        {
            public WolfPlaceDiceBet()
            {
                game = "dice";
            }
            public string rule { get; set; }
            public string multiplier { get; set; }
            public string bet_value { get; set; }

        }

        public class WolfPlaceLimboBet : WolfPlaceBet
        {
            public WolfPlaceLimboBet()
            {
                game = "limbo";
            }
            public string multiplier { get; set; }
        }

        public class WBBaseBet
        {
            public string hash { get; set; }
            public int nonce { get; set; }
            public string user_seed { get; set; }
            public string currency { get; set; }
            public string amount { get; set; }
            public string profit { get; set; }
            public string state { get; set; }
            public long published_at { get; set; }
            public Game game { get; set; }
            public User user { get; set; }
        }
        public class WBDiceBet : WBBaseBet
        {
            public string multiplier { get; set; }
            public string bet_value { get; set; }
            public string result_value { get; set; }
            public string server_seed_hashed { get; set; }
        }
        public class WBLimboBet : WBBaseBet
        {
            public string multiplier { get; set; }
            public string result_value { get; set; }
            public string server_seed_hashed { get; set; }
        }

        public class WolfUserBalance
        {
            public string amount { get; set; }
            public string currency { get; set; }
            public string withdraw_fee { get; set; }
            public string withdraw_minimum_amount { get; set; }
            public bool payment_id_required { get; set; }

        }

        public class WolfBaseBetResult
        {

            public WolfUserBalance userBalance { get; set; }
        }
        public class WolfDiceBetResult
        {
            public WBDiceBet bet { get; set; }
            public WolfUserBalance userBalance { get; set; }
        }
        public class WolfLimboBetResult
        {
            public WBLimboBet bet { get; set; }
            public WolfUserBalance userBalance { get; set; }
        }
        public class WolfRangeBetResult
        {
            public WolfRangeDiceBet bet { get; set; }
            public WolfUserBalance userBalance { get; set; }
        }

        public class WolfRangeDiceBet: WBDiceBet
        {
            
            public string bet_value_first { get; set; }
            public string bet_value_second { get; set; }
            public string bet_value_third { get; set; }
            public string bet_value_fourth { get; set; }
        }

      

       

    }
}
