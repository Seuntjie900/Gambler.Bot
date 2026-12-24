using System.Net;
using System.Text.Json;
using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Core.Helpers;
using Gambler.Bot.Core.Sites;
using Gambler.Bot.Core.Sites.Classes;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gambler.Bot.Sites.Tests;

/// <summary>What the live tests of December 2026 turned up, replayed with the answers the sites gave.</summary>
public sealed class LiveFindingsReplayTests
{
    const string Url = "https://site.test";

    readonly ReplaySiteClient client = new();
    readonly List<(ErrorType Type, string Message)> errors = new();

    async Task<T> LogIn<T>(T site, bool browser = false) where T : BaseSite
    {
        site.SiteClientFactory = new ReplaySiteClientFactory(client);
        site.Error += (_, e) => errors.Add((e.Type, e.Message));
        site.LoginFinished += (_, _) => { };
        site.OnBrowserBypassRequired = _ => Task.FromResult(new BrowserConfig { Cookies = new CookieContainer(), Headers = new(), UserAgent = "test", scriptResponse = "token" });
        Assert.True(browser
            ? await site.BrowserLogin(Url)
            : await site.LogIn(Url, new[] { new LoginParamValue { Param = site.LoginParams[0], Value = "key" } }));
        return site;
    }

    [Fact]
    public async Task BchGames_Balance_IsRightAtOnce_AndLatePushesDoNotUpsetIt()
    {
        static string Balance(long after) => $$$"""{"data":{"balance":{"after":{{{after}}},"before":0} } }""";
        static string Dice(long profit) => $$$"""
            {"data":{"playDice":{"id":1,"isWin":{{{(profit > 0 ? "true" : "false")}}},"profit":{{{profit}}},"amount":100,"multiplier":2,
             "details":{"result":10,"dividingPoint":49.5,"mode":"RollUnder"},"provablyFair":{"clientSeed":"c","nonce":1,"serverSeed":{"hash":"s"} } } } }
            """;
        var socket = new GraphqlReplaySocket()
            .On("Authenticate", """{"data":{"authenticate":{"_id":"u","username":"t","authToken":"x"}}}""")
            .On("balance", Balance(1000))
            .On("activeSinglePlayerGameBetServerSeed", """{"data":{"activeSinglePlayerGameBetServerSeed":{"hash":"s","betsMade":0}}}""")
            .On("playDice", Dice(98), Dice(-100));
        client.Sockets = _ => socket;
        var site = await LogIn(new BCHGames(NullLogger.Instance), browser: true);
        var bet = new PlaceDiceBet(0.000001m, false, 49.5m);

        await site.PlaceBet(bet);
        Assert.Equal(0.00001098m, site.Stats.Balance);
        socket.Push("balance", Balance(900)); // the first bet's stake, only now
        Assert.Equal(0.00001098m, site.Stats.Balance);
        await site.PlaceBet(bet);
        Assert.Equal(0.00000998m, site.Stats.Balance);

        socket.Push("balance", Balance(5998)); // a deposit counts once the betting pauses
        for (int i = 0; i < 100 && site.Stats.Balance != 0.00005998m; i++)
            await Task.Delay(100);
        Assert.Equal(0.00005998m, site.Stats.Balance);
        site.Disconnect();
    }

    [Fact]
    public async Task Stake_Crash_WaitsUntilTheSiteTakesBets()
    {
        int refusals = 2;
        client.On(HttpMethod.Post, "_api/graphql", request => new HttpResponseMessage
        {
            Content = new StringContent(
                request.Body!.Contains("CrashGameLookup") ? """{"data":{"crashGame":{"id":"r1","status":"crash","crashpoint":3}}}"""
                : !request.Body.Contains("MultiplayerCrashBet") ? """{"data":{"user":{"id":"u1","balances":[{"available":{"currency":"btc","amount":10}}],"statistic":[]}}}"""
                : refusals-- > 0 ? """{"errors":[{"message":"You can't enter while the game is starting."}]}"""
                : """{"data":{"multiplayerCrashBet":{"id":"b1","gameId":"r1","amount":1,"currency":"btc","cashoutAt":2,"result":"pending"}}}""")
        });
        var site = await LogIn(new Stake(NullLogger.Instance));

        var bet = Assert.IsType<CrashBet>(await site.PlaceBet(new PlaceCrashBet(2, 1)));

        Assert.True(bet.IsWin);
        Assert.Equal(3, client.Requests.Count(request => request.Body!.Contains("MultiplayerCrashBet")));
        Assert.Empty(errors);
    }

    const string AmountIssue = """{"code":"custom","path":["bet_amount"],"message":"Amount must be at least 0.10"}""";
    const string TargetIssue = """{"origin":"number","code":"too_small","minimum":0.01,"path":["game_params","target"],"message":"Too small: expected number to be >=0.01"}""";

    [Theory]
    [DecimalData("[" + AmountIssue + "]", 0, ErrorType.BetTooLow, "Amount must be at least 0.10")]
    [DecimalData("[" + TargetIssue + "," + AmountIssue + "]", 0, ErrorType.InvalidBet, "Too small: expected number to be >=0.01. Amount must be at least 0.10")]
    [DecimalData("Bad request", 5, ErrorType.BalanceTooLow, "more than your balance")]
    [DecimalData("Bad request", 0, ErrorType.InvalidBet, "Bad request")]
    public async Task Frogbet_Refusals_SayWhatIsWrong(string answer, int amount, ErrorType type, string message)
    {
        client.On(HttpMethod.Post, "https://api.frogbet.com/api/v1/auth/refresh", """{"access_token":"a","expires_in":900}""");
        client.On(HttpMethod.Post, "https://api.frogbet.com/api/v1/user/wallet/switch", """{"success":true,"active_wallet":{"currency":"USDT"}}""");
        client.On(HttpMethod.Post, "https://api.frogbet.com/api/v1/originals/hilo/start", JsonSerializer.Serialize(new { message = answer }), HttpStatusCode.BadRequest);
        var site = await LogIn(new Frogbet(NullLogger.Instance), browser: true);

        Assert.Null(await site.PlaceBet(new Common.Games.HiLo.PlaceHiLoBet(amount, true, 46m)));

        var error = Assert.Single(errors);
        Assert.Equal(type, error.Type);
        Assert.Contains(message, error.Message);
    }

    [Fact]
    public async Task WinDice_ChanceLimit_IsAnInvalidBet()
    {
        client.On(HttpMethod.Get, "api/v1/api/user", """{"status":"success"}""");
        client.On(HttpMethod.Get, "api/v1/api/stats", """{"status":"success"}""");
        client.On(HttpMethod.Get, "api/v1/api/seed", """{"status":"success"}""");
        foreach (string path in new[] { "user", "stats", "seed" })
            client.On(HttpMethod.Get, path, """{"status":"success"}""");
        client.On(HttpMethod.Post, "roll", """{"status":"error","message":"Chance min 0.010000 / max 97.000000"}""");
        var site = await LogIn(new WinDice(NullLogger.Instance));

        Assert.Null(await site.PlaceBet(new PlaceDiceBet(1, true, 99)));

        Assert.Equal(ErrorType.InvalidBet, Assert.Single(errors).Type);
        site.Disconnect();
    }

    /// <summary>What the sites paid on a winning 0.000001 bet, rounded down to a satoshi.</summary>
    [Theory]
    [DecimalData(25, 0.00000292)]
    [DecimalData(35, 0.0000018)]
    [DecimalData(49.5, 0.00000097)]
    [DecimalData(75, 0.0000003)]
    [DecimalData(85, 0.00000015)]
    public void WinDice_Edge_MatchesWhatItPays(decimal chance, decimal paid)
    {
        decimal profit = 0.000001m * (100 - new WinDice(NullLogger.Instance).DiceSettings.Edge) / chance - 0.000001m;
        Assert.Equal(paid, Math.Floor(profit * 100000000m) / 100000000m);
    }

    [Fact]
    public async Task DuckDice_LogsIn_WithoutABalanceInTheCurrency()
    {
        client.On(HttpMethod.Get, "bot/user-info", """{"username":"t","balances":[{"currency":"DOGE","main":"5"}]}""");
        client.On(HttpMethod.Get, "bot/stats/btc", """{"bets":0,"wins":0}""");
        client.On(HttpMethod.Get, "load/btc", """{"user":{"balances":{"main":"0"}}}""");
        client.On(HttpMethod.Get, "stat/btc", """{"bets":0,"wins":0}""");

        var site = await LogIn(new DuckDice(NullLogger.Instance));

        Assert.Equal(0, site.Stats.Balance);
        site.Disconnect();
    }
}
