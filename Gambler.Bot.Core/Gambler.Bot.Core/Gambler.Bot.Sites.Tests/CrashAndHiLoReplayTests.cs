using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.HiLo;
using Gambler.Bot.Core.Helpers;
using Gambler.Bot.Core.Sites;
using Gambler.Bot.Core.Sites.Classes;
using Microsoft.Extensions.Logging.Abstractions;
using System.Net;
using System.Text.Json;

namespace Gambler.Bot.Sites.Tests;

/// <summary>
/// Crash and high/low on each site against canned answers. The requests and answers are written from
/// the sites' own page scripts, not captured traffic, so these check that the bot plays a round the
/// way the pages do, not that the live sites still work that way.
/// </summary>
public sealed class CrashAndHiLoReplayTests
{
    const string Url = "https://site.test";

    readonly ReplaySiteClient client = new();
    readonly List<(ErrorType Type, string Message)> errors = new();

    async Task<T> LogIn<T>(T site, bool browser = false) where T : BaseSite
    {
        site.SiteClientFactory = new ReplaySiteClientFactory(client);
        site.Error += (_, e) => errors.Add((e.Type, e.Message));
        site.OnBrowserBypassRequired += _ => Task.FromResult(new BrowserConfig
        {
            Cookies = new CookieContainer(),
            Headers = new Dictionary<string, string>(),
            UserAgent = "test",
            scriptResponse = "test-token"
        });
        Assert.True(browser
            ? await site.BrowserLogin(Url)
            : await site.LogIn(Url, new[] { new LoginParamValue { Param = site.StaticLoginParams[0], Value = "key" } }));
        return site;
    }

    static JsonElement Body(SentRequest request) => JsonDocument.Parse(request.Body!).RootElement;

    #region Stake

    Task<Stake> Stake()
    {
        client.On(HttpMethod.Post, "_api/graphql", """
            {"data":{"user":{"id":"u1","balances":[{"available":{"currency":"btc","amount":10}}],"statistic":[]}}}
            """);
        return LogIn(new Stake(NullLogger.Instance));
    }

    static string StakeHiLo(string field, bool active, string rank, decimal payout) => $$$$"""
        {"{{{{field}}}}":{"id":"b1","active":{{{{(active ? "true" : "false")}}}},"amount":2,"payout":{{{{payout}}}},"currency":"btc","nonce":7,
         "state":{"startCard":{"suit":"S","rank":"8"},"rounds":[{"card":{"suit":"H","rank":"{{{{rank}}}}"},"guess":"higherEqual","payoutMultiplier":2.145}]}}}
        """;

    [Fact]
    public async Task Stake_HiLo_Win_GuessesOnceAndCashesOut()
    {
        Stake site = await Stake();
        client.On(HttpMethod.Post, "_api/casino/hilo/bet", """{"hiloBet":{"id":"b1","active":true,"amount":2}}""");
        client.On(HttpMethod.Post, "_api/casino/hilo/next", StakeHiLo("hiloNext", true, "J", 0));
        client.On(HttpMethod.Post, "_api/casino/hilo/cashout", StakeHiLo("hiloCashout", false, "J", 4.29m));

        var bet = Assert.IsType<HiLoBet>(await site.PlaceBet(new PlaceHiLoBet(2, true, 46m) { GUID = "g" }));

        JsonElement start = Body(client.SentTo("_api/casino/hilo/bet").Single());
        Assert.Equal("8", start.GetProperty("startCard").GetProperty("rank").GetString()); // 8 to K: 6 of 13
        Assert.Equal(2m, start.GetProperty("amount").GetDecimal());
        Assert.Equal("btc", start.GetProperty("currency").GetString());
        Assert.Equal("higherEqual", Body(client.SentTo("_api/casino/hilo/next").Single()).GetProperty("guess").GetString());
        Assert.Single(client.SentTo("_api/casino/hilo/cashout"));
        Assert.Equal(("b1", "g", 8, 11, 2.29m, true), (bet.BetID, bet.Guid, bet.Card, bet.Result, bet.Profit, bet.IsWin));
        Assert.Equal(12.29m, site.Stats.Balance);
        Assert.Empty(errors);
    }

    [Fact]
    public async Task Stake_HiLo_Loss_DoesNotCashOut()
    {
        Stake site = await Stake();
        client.On(HttpMethod.Post, "_api/casino/hilo/bet", """{"hiloBet":{"id":"b1","active":true,"amount":2}}""");
        client.On(HttpMethod.Post, "_api/casino/hilo/next", StakeHiLo("hiloNext", false, "3", 0));

        var bet = Assert.IsType<HiLoBet>(await site.PlaceBet(new PlaceHiLoBet(2, true, 46m)));

        Assert.Empty(client.SentTo("_api/casino/hilo/cashout"));
        Assert.Equal((false, -2m), (bet.IsWin, bet.Profit));
        Assert.Equal((8m, 1L), (site.Stats.Balance, site.Stats.Losses));
    }

    [Theory]
    [DecimalData(true, "K")]
    [DecimalData(false, "A")]
    public async Task Stake_HiLo_OneRank_GuessesEqual(bool high, string card)
    {
        Stake site = await Stake();
        client.On(HttpMethod.Post, "_api/casino/hilo/bet", """{"hiloBet":{"id":"b1","active":true,"amount":2}}""");
        client.On(HttpMethod.Post, "_api/casino/hilo/next", StakeHiLo("hiloNext", false, "5", 0));

        await site.PlaceBet(new PlaceHiLoBet(2, high, 5m));

        Assert.Equal(card, Body(client.SentTo("_api/casino/hilo/bet").Single()).GetProperty("startCard").GetProperty("rank").GetString());
        Assert.Equal("equal", Body(client.SentTo("_api/casino/hilo/next").Single()).GetProperty("guess").GetString());
    }

    [Fact]
    public async Task Stake_HiLo_Refused_ReportsTheSitesError()
    {
        Stake site = await Stake();
        client.On(HttpMethod.Post, "_api/casino/hilo/bet", """{"errors":[{"message":"You do not have enough balance to do that."}]}""");

        Assert.Null(await site.PlaceBet(new PlaceHiLoBet(2, true, 46m)));

        Assert.Equal(ErrorType.BalanceTooLow, Assert.Single(errors).Type);
        Assert.Empty(client.SentTo("_api/casino/hilo/next"));
    }

    [Fact]
    public async Task Stake_HiLo_CashoutKeepsFailing_SaysTheRoundMayBeOpen_AndCountsNothing()
    {
        Stake site = await Stake();
        client.On(HttpMethod.Post, "_api/casino/hilo/bet", """{"hiloBet":{"id":"b1","active":true,"amount":2}}""");
        client.On(HttpMethod.Post, "_api/casino/hilo/next", StakeHiLo("hiloNext", true, "J", 0));
        client.On(HttpMethod.Post, "_api/casino/hilo/cashout", "<html>", HttpStatusCode.BadGateway);

        Assert.Null(await site.PlaceBet(new PlaceHiLoBet(2, true, 46m)));

        Assert.Equal(3, client.SentTo("_api/casino/hilo/cashout").Count);
        var error = Assert.Single(errors);
        Assert.Equal(ErrorType.Unknown, error.Type);
        Assert.Contains("may still be open", error.Message);
        Assert.Equal(0, site.Stats.Bets);
    }

    [Theory]
    [DecimalData("2.5", true, 1)]
    [DecimalData("1.99", false, -1)]
    public async Task Stake_Crash_WaitsForTheRoundToCrash(string crash, bool win, decimal profit)
    {
        var lookups = 0;
        client.On(HttpMethod.Post, "_api/graphql", request =>
        {
            string body = request.Body!;
            string answer = body.Contains("CrashGameLookup")
                ? ++lookups == 1
                    ? """{"data":{"crashGame":{"id":"r1","status":"in_progress","multiplier":3}}}"""
                    : $$$$"""{"data":{"crashGame":{"id":"r1","status":"crash","multiplier":{{{{crash}}}},"crashpoint":null}}}"""
                : body.Contains("MultiplayerCrashBet")
                    ? """{"data":{"multiplayerCrashBet":{"id":"b1","gameId":"r1","amount":1,"currency":"btc","cashoutAt":2,"result":"pending"}}}"""
                    : """{"data":{"user":{"id":"u1","balances":[{"available":{"currency":"btc","amount":10}}],"statistic":[]}}}""";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer) };
        });
        var site = await LogIn(new Stake(NullLogger.Instance));

        var bet = Assert.IsType<CrashBet>(await site.PlaceBet(new PlaceCrashBet(2, 1) { GUID = "g" }));

        Assert.Equal(2, lookups);
        Assert.Equal(("b1", win, profit), (bet.BetID, bet.IsWin, bet.Profit));
        Assert.Equal(10 + profit, site.Stats.Balance);
        JsonElement sent = Body(client.Requests.Single(r => r.Body!.Contains("MultiplayerCrashBet"))).GetProperty("variables");
        Assert.Equal((1m, 2m, "btc"), (sent.GetProperty("amount").GetDecimal(), sent.GetProperty("cashoutAt").GetDecimal(), sent.GetProperty("currency").GetString()));
    }

    #endregion

    #region WolfBet

    Task<WolfBet> WolfBet()
    {
        client.On(HttpMethod.Get, "user/balances", """{"user":{"login":"t"},"balances":[{"amount":"10","currency":"btc"}]}""");
        client.On(HttpMethod.Get, "user/stats/bets", """{"dice":{}}""");
        return LogIn(new WolfBet(NullLogger.Instance));
    }

    static string WolfRound(int status, string bets, string profit) => $$$"""
        {"bet":{"hash":"h1","nonce":4,"user_seed":"c","server_seed_hashed":"s","currency":"btc","amount":"2.00000000","profit":"{{{profit}}}",
         "status":{{{status}}},"bets":[{{{bets}}}]},"userBalance":{"amount":"11.5","currency":"btc"}}
        """;

    [Fact]
    public async Task WolfBet_HiLo_Win()
    {
        WolfBet site = await WolfBet();
        client.On(HttpMethod.Post, "user/hilo/play", WolfRound(4, "", "0"));
        // card 23 is the jack of the second suit
        client.On(HttpMethod.Post, "user/hilo/play", WolfRound(3, """{"rule":"high","bet_value":7,"result_value":23,"status":1,"multiplier":"2.1451"}""", "0"));
        client.On(HttpMethod.Get, "user/hilo/finish", WolfRound(1, """{"rule":"high","bet_value":7,"result_value":23,"status":1,"multiplier":"2.1451"}""", "2.2902"));

        var bet = Assert.IsType<HiLoBet>(await site.PlaceBet(new PlaceHiLoBet(2, true, 46m)));

        var sent = client.SentTo("user/hilo/play").Select(Body).ToList();
        Assert.Equal(("start", "high"), (sent[0].GetProperty("rule").GetString(), sent[1].GetProperty("rule").GetString()));
        Assert.Equal(7, sent[1].GetProperty("bet_value").GetInt32());
        Assert.Equal("2.00000000", sent[1].GetProperty("amount").GetString());
        Assert.Equal((46.15m, 2.145m), (sent[1].GetProperty("win_chance").GetDecimal(), sent[1].GetProperty("multiplier").GetDecimal()));
        Assert.Equal(("h1", 8, 11, 2.2902m, true), (bet.BetID, bet.Card, bet.Result, bet.Profit, bet.IsWin));
        Assert.Equal(11.5m, site.Stats.Balance);
        Assert.Empty(errors);
    }

    [Fact]
    public async Task WolfBet_HiLo_Loss()
    {
        WolfBet site = await WolfBet();
        client.On(HttpMethod.Post, "user/hilo/play", WolfRound(4, "", "0"));
        client.On(HttpMethod.Post, "user/hilo/play", WolfRound(0, """{"rule":"low","result_value":"12","status":0}""", "-2"));

        var bet = Assert.IsType<HiLoBet>(await site.PlaceBet(new PlaceHiLoBet(2, false, 46m)));

        Assert.Equal((6, 13, -2m, false), (bet.Card, bet.Result, bet.Profit, bet.IsWin));
        Assert.Empty(client.SentTo("user/hilo/finish"));
    }

    [Fact]
    public async Task WolfBet_HiLo_Refused()
    {
        WolfBet site = await WolfBet();
        client.On(HttpMethod.Post, "user/hilo/play", """{"error":{"message":"Insufficient balance"}}""", HttpStatusCode.UnprocessableEntity);

        Assert.Null(await site.PlaceBet(new PlaceHiLoBet(2, false, 46m)));

        Assert.Equal((ErrorType.BalanceTooLow, "Insufficient balance"), Assert.Single(errors));
        Assert.Single(client.SentTo("user/hilo/play"));
    }

    #endregion

    #region Frogbet

    async Task<Frogbet> Frogbet()
    {
        client.On(HttpMethod.Post, "https://api.frogbet.com/api/v1/auth/refresh", """{"access_token":"a","expires_in":900}""");
        client.On(HttpMethod.Post, "https://api.frogbet.com/api/v1/user/wallet/switch", """{"success":true,"active_wallet":{"currency":"USDT"}}""");
        return await LogIn(new Frogbet(NullLogger.Instance), browser: true);
    }

    const string FrogHiLo = "https://api.frogbet.com/api/v1/originals/hilo/";

    IReadOnlyList<SentRequest> FrogSent(string end) => client.Requests.Where(r => r.Path.EndsWith(end)).ToList();

    [Fact]
    public async Task Frogbet_HiLo_SkipsToTheRightCard_ThenCashesOut()
    {
        Frogbet site = await Frogbet();
        client.On(HttpMethod.Post, FrogHiLo + "start", """{"round_id":"r1","bet_amount":"2.00","starting_card":{"value":2}}""");
        client.On(HttpMethod.Post, FrogHiLo + "r1/action", """{"next_card":{"value":12}}""");
        client.On(HttpMethod.Post, FrogHiLo + "r1/action", """{"next_card":{"value":7}}""");
        client.On(HttpMethod.Post, FrogHiLo + "r1/action", """{"correct":true,"next_card":{"value":9},"multiplier":2.145}""");
        client.On(HttpMethod.Post, FrogHiLo + "r1/cashout", """{"payout_multiplier":"2.145","profit":"2.29"}""");

        var bet = Assert.IsType<HiLoBet>(await site.PlaceBet(new PlaceHiLoBet(2, true, 46m)));

        Assert.Equal(new[] { "skip", "skip", "higher" }, FrogSent("r1/action").Select(r => Body(r).GetProperty("action").GetString()));
        Assert.Equal(("r1", 7, 9, 2.29m, true), (bet.BetID, bet.Card, bet.Result, bet.Profit, bet.IsWin)); // 8 to K: 6 of 13
        Assert.Equal(2.29m, site.Stats.Balance);
        Assert.Empty(errors);
    }

    [Fact]
    public async Task Frogbet_HiLo_TheSameRankLoses()
    {
        Frogbet site = await Frogbet();
        client.On(HttpMethod.Post, FrogHiLo + "start", """{"round_id":"r1","bet_amount":"2.00","starting_card":{"value":7}}""");
        client.On(HttpMethod.Post, FrogHiLo + "r1/action", """{"correct":false,"next_card":{"value":7}}""");

        var bet = Assert.IsType<HiLoBet>(await site.PlaceBet(new PlaceHiLoBet(2, true, 46m)));

        Assert.Equal((false, -2m), (bet.IsWin, bet.Profit));
        Assert.Empty(FrogSent("r1/cashout"));
    }

    [Fact]
    public async Task Frogbet_HiLo_AfterManySkips_TakesTheMirrorCard()
    {
        Frogbet site = await Frogbet();
        client.On(HttpMethod.Post, FrogHiLo + "start", """{"round_id":"r1","bet_amount":"2.00","starting_card":{"value":7}}""");
        // the 7 also gives 6 of 13, but only the other way round... so ask for 5 of 13: 8 up, or 6 down
        client.On(HttpMethod.Post, FrogHiLo + "r1/action", r => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(r.Body!.Contains("skip") ? """{"next_card":{"value":6}}""" : """{"correct":false,"next_card":{"value":10}}""")
        });

        var bet = Assert.IsType<HiLoBet>(await site.PlaceBet(new PlaceHiLoBet(2, true, 38m)));

        Assert.Equal(20, FrogSent("r1/action").Count(r => r.Body!.Contains("skip")));
        Assert.Equal((false, 6, HiLoCards.Chance(5)), (bet.High, bet.Card, bet.Chance));
    }

    #endregion

    #region BCH.Games

    async Task<(BCHGames Site, GraphqlReplaySocket Socket)> Bch(Action<GraphqlReplaySocket> answers)
    {
        var socket = new GraphqlReplaySocket()
            .On("Authenticate", """{"data":{"authenticate":{"_id":"u","username":"t","authToken":"x"}}}""")
            .On("balance", """{"data":{"balance":{"after":100000000,"before":0}}}""")
            .On("activeSinglePlayerGameBetServerSeed", """{"data":{"activeSinglePlayerGameBetServerSeed":{"hash":"s","betsMade":0}}}""");
        answers(socket);
        client.Sockets = _ => socket;
        return (await LogIn(new BCHGames(NullLogger.Instance), browser: true), socket);
    }

    static string BchBet(bool win, long profit, string drawn) => $$$"""
        "id":55,"isWin":{{{(win ? "true" : "false")}}},"profit":{{{profit}}},"amount":1000,"multiplier":2.1016,
        "details":{"__typename":"HiloGameDetails","cards":["♠8","{{{drawn}}}"],"picks":["HigherOrSame"]},
        "provablyFair":{"clientSeed":"c","nonce":3,"serverSeed":{"hash":"s"}}
        """;

    [Fact]
    public async Task BchGames_HiLo_Win()
    {
        var (site, socket) = await Bch(s => s
            .On("playHilo", """{"data":{"playHilo":{"_id":"g1","amount":1000,"details":{"__typename":"HiloGameDetails","cards":["♠8"],"picks":[]}}}}""")
            .On("hiloPick", """{"data":{"hiloPick":{"__typename":"SinglePlayerGameBetInProgress","_id":"g1"}}}""")
            .On("hiloCashout", $$"""{"data":{"hiloCashout":{ {{BchBet(true, 1101, "♦10")}} } } }"""));

        var bet = Assert.IsType<HiLoBet>(await site.PlaceBet(new PlaceHiLoBet(0.00001m, true, 46m)));

        JsonElement start = socket.SentTo("playHilo").Single().Variables;
        Assert.Equal(("♠8", 1000L), (start.GetProperty("card").GetString(), start.GetProperty("amount").GetInt64()));
        Assert.Equal("HigherOrSame", socket.SentTo("hiloPick").Single().Variables.GetProperty("pick").GetString());
        Assert.Equal(("55", 8, 10, 0.00001101m, true), (bet.BetID, bet.Card, bet.Result, bet.Profit, bet.IsWin));
        Assert.Empty(errors);
        site.Disconnect();
    }

    [Fact]
    public async Task BchGames_HiLo_Loss()
    {
        var (site, socket) = await Bch(s => s
            .On("playHilo", """{"data":{"playHilo":{"_id":"g1","amount":1000}}}""")
            .On("hiloPick", $$"""{"data":{"hiloPick":{"__typename":"SinglePlayerGameBet", {{BchBet(false, -1000, "♣A")}} } } }"""));

        var bet = Assert.IsType<HiLoBet>(await site.PlaceBet(new PlaceHiLoBet(0.00001m, true, 46m)));

        Assert.Equal((1, -0.00001m, false), (bet.Result, bet.Profit, bet.IsWin));
        Assert.Empty(socket.SentTo("hiloCashout"));
        site.Disconnect();
    }

    const string Countdown = """{"data":{"crash":{"__typename":"CrashGameEvent_Countdown","round":{"id":9}}}}""";

    [Fact]
    public async Task BchGames_Crash_JoinsTheOpenRound_AndReadsTheResult()
    {
        var (site, socket) = await Bch(s => s
            .On("subscription { crash", Countdown)
            .On("playCrash", """{"data":{"playCrash":{"id":77,"amount":1000,"autoCashoutAt":2}}}""")
            .On("crashWaitForBetFinalization", """{"data":{"crashWaitForBetFinalization":{"id":77,"isWin":true,"profit":1000}}}""")
            .On("crashRound", """{"data":{"crashRound":{"id":9,"done":false,"crashPoint":null}}}""", """{"data":{"crashRound":{"id":9,"done":true,"crashPoint":3.4}}}"""));

        var bet = Assert.IsType<CrashBet>(await site.PlaceBet(new PlaceCrashBet(2, 0.00001m)));

        JsonElement sent = socket.SentTo("playCrash").Single().Variables;
        Assert.Equal((9m, 1000L, 2m), (sent.GetProperty("crashRoundId").GetDecimal(), sent.GetProperty("amount").GetInt64(), sent.GetProperty("autoCashoutAt").GetDecimal()));
        Assert.Equal(("77", 3.4m, 0.00001m, true), (bet.BetID, bet.Crash, bet.Profit, bet.IsWin));
        Assert.Empty(errors);
        site.Disconnect();
    }

    [Fact]
    public async Task BchGames_Crash_ARoundThatJustStarted_TriesTheNextOne()
    {
        var (site, socket) = await Bch(s => s
            .On("subscription { crash", Countdown, Countdown.Replace("9", "10"))
            .On("playCrash", """{"errors":[{"message":"Round already started"}]}""", """{"data":{"playCrash":{"id":77,"amount":1000,"autoCashoutAt":2}}}""")
            .On("crashWaitForBetFinalization", """{"data":{"crashWaitForBetFinalization":{"id":77,"isWin":false,"profit":-1000}}}""")
            .On("crashRound", """{"data":{"crashRound":{"id":10,"done":true,"crashPoint":1.2}}}"""));

        var bet = Assert.IsType<CrashBet>(await site.PlaceBet(new PlaceCrashBet(2, 0.00001m)));

        Assert.Equal(new[] { 9m, 10m }, socket.SentTo("playCrash").Select(o => o.Variables.GetProperty("crashRoundId").GetDecimal()));
        Assert.False(bet.IsWin);
        site.Disconnect();
    }

    [Fact]
    public async Task BchGames_Crash_DisconnectingDuringTheRound_EndsTheBetSoon()
    {
        // no answer to crashWaitForBetFinalization: the round is still running
        var (site, socket) = await Bch(s => s
            .On("subscription { crash", Countdown)
            .On("playCrash", """{"data":{"playCrash":{"id":77,"amount":1000,"autoCashoutAt":2}}}"""));
        Task<Bet> bet = site.PlaceBet(new PlaceCrashBet(2, 0.00001m));
        for (int i = 0; i < 100 && socket.SentTo("crashWaitForBetFinalization").Count == 0; i++)
            await Task.Delay(50);
        Assert.Single(socket.SentTo("crashWaitForBetFinalization"));
        Assert.False(bet.IsCompleted);

        site.Disconnect();

        Assert.Null(await bet.WaitAsync(TimeSpan.FromSeconds(8)));
        Assert.Contains("result unknown", Assert.Single(errors).Message);
    }

    [Fact]
    public async Task BchGames_Crash_NoBalance_IsNotTriedAgain()
    {
        var (site, socket) = await Bch(s => s
            .On("subscription { crash", Countdown)
            .On("playCrash", """{"errors":[{"message":"Insufficient balance"}]}"""));

        Assert.Null(await site.PlaceBet(new PlaceCrashBet(2, 0.00001m)));

        Assert.Single(socket.SentTo("playCrash"));
        Assert.Equal(ErrorType.BalanceTooLow, Assert.Single(errors).Type);
        site.Disconnect();
    }

    #endregion

    [Fact]
    public void Sites_OfferTheGamesTheyImplement_WithSettings()
    {
        foreach (BaseSite site in new BaseSite[] { new Stake(NullLogger.Instance), new WolfBet(NullLogger.Instance), new Frogbet(NullLogger.Instance), new BCHGames(NullLogger.Instance) })
        {
            Assert.Equal(site is iHiLo, site.SupportedGames.Contains(Games.HiLo));
            Assert.Equal(site is iCrash, site.SupportedGames.Contains(Games.Crash));
            foreach (Games game in site.SupportedGames)
            {
                Assert.NotNull(site.GetGameSettings(game));
                Assert.Same(site.GetGameSettings(game), site.SiteDetails.GameSettings[game.ToString()]);
            }
        }
    }
}
