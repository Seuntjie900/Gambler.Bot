using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Core.Sites;
using Gambler.Bot.Core.Sites.Classes;
using Microsoft.Extensions.Logging.Abstractions;
using System.Net;
using System.Text.Json;

namespace Gambler.Bot.Sites.Tests;

/// <summary>
/// WolfBet against canned API responses. The responses are written from the site's own
/// response classes (WolfBetProfile, WolfBetStats, WolfDiceBetResult), not captured traffic,
/// so they check how the bot builds requests and reads answers, not the live API's shape.
/// </summary>
public sealed class WolfBetReplayTests : IDisposable
{
    const string Url = "https://wolfbet.test";

    const string Balances = """
        {"user":{"login":"tester"},"balances":[{"amount":"1.50000000","currency":"btc"},{"amount":"3","currency":"eth"}]}
        """;

    const string BetStats = """
        {"dice":{"btc":{"total_bets":"10","win":"4","lose":"6","waggered":"0.5","currency":"btc","profit":"-0.1"}}}
        """;

    static string BetResult(string betValue, string roll, string profit, string state) => $$$"""
        {"bet":{"hash":"bet-hash-1","nonce":42,"user_seed":"client-seed","currency":"btc","amount":"0.00000100",
                "profit":"{{{profit}}}","state":"{{{state}}}","multiplier":"1.98","bet_value":"{{{betValue}}}",
                "result_value":"{{{roll}}}","server_seed_hashed":"server-hash"},
         "userBalance":{"amount":"1.49999900","currency":"btc"}}
        """;

    readonly ReplaySiteClient client = new();
    readonly WolfBet site;

    public WolfBetReplayTests()
    {
        site = new WolfBet(NullLogger.Instance) { SiteClientFactory = new ReplaySiteClientFactory(client) };
        client.On(HttpMethod.Get, "user/balances", Balances);
        client.On(HttpMethod.Get, "user/stats/bets", BetStats);
    }

    public void Dispose() => site.Disconnect();

    Task<bool> LogIn(string apiKey = "test-key") =>
        site.LogIn(Url, new[] { new LoginParamValue { Param = site.StaticLoginParams[0], Value = apiKey } });

    [Fact]
    public async Task LogIn_SendsTheApiKey_AndReadsBalanceAndStats()
    {
        Assert.True(await LogIn("my-key"));

        SentRequest balances = client.SentTo("user/balances")[0];
        Assert.Equal("Bearer my-key", balances.Headers["authorization"]);
        Assert.Equal(new Uri(Url + "/api/v1/"), client.BaseAddress);
        Assert.Equal(1.5m, site.Stats.Balance);
        Assert.Equal(10, site.Stats.Bets);
        Assert.Equal(4, site.Stats.Wins);
        Assert.Equal(6, site.Stats.Losses);
        Assert.Equal(0.5m, site.Stats.Wagered);
        Assert.Equal(-0.1m, site.Stats.Profit);
        Assert.Empty(client.Unexpected);
    }

    [Fact]
    public async Task LogIn_RejectedKey_Fails()
    {
        var rejected = new ReplaySiteClient()
            .On(HttpMethod.Get, "user/balances", """{"error":"Unauthenticated."}""", HttpStatusCode.Unauthorized);
        var other = new WolfBet(NullLogger.Instance) { SiteClientFactory = new ReplaySiteClientFactory(rejected) };

        bool loggedIn = await other.LogIn(Url, new[] { new LoginParamValue { Param = other.StaticLoginParams[0], Value = "bad" } });

        Assert.False(loggedIn);
        Assert.Empty(rejected.SentTo("user/stats/bets"));
    }

    [Theory]
    [DecimalData(true, "over", "50.49")]
    [DecimalData(false, "under", "49.5")]
    public async Task PlaceDiceBet_SendsTheRuleTargetAndMultiplier(bool high, string rule, string target)
    {
        client.On(HttpMethod.Post, "bet/place", BetResult(target, "75.12", "0.00000098", "win"));
        await LogIn();

        await site.PlaceDiceBet(new PlaceDiceBet(0.000001m, high, 49.5m));

        using JsonDocument sent = JsonDocument.Parse(client.SentTo("bet/place").Single().Body!);
        JsonElement bet = sent.RootElement;
        Assert.Equal("0.00000100", bet.GetProperty("amount").GetString());
        Assert.Equal("btc", bet.GetProperty("currency").GetString());
        Assert.Equal("dice", bet.GetProperty("game").GetString());
        Assert.Equal(rule, bet.GetProperty("rule").GetString());
        Assert.Equal(target, bet.GetProperty("bet_value").GetString());
        Assert.Equal("2", bet.GetProperty("multiplier").GetString()); // (100 - 1% edge) / 49.5
    }

    [Fact]
    public async Task PlaceDiceBet_ReadsTheResult_AndUpdatesStats()
    {
        client.On(HttpMethod.Post, "bet/place", BetResult("50.49", "75.12", "0.00000098", "win"));
        await LogIn();
        var place = new PlaceDiceBet(0.000001m, true, 49.5m) { GUID = "guid-1" };

        DiceBet? bet = await site.PlaceDiceBet(place);

        Assert.NotNull(bet);
        Assert.Equal("bet-hash-1", bet!.BetID);
        Assert.Equal("guid-1", bet.Guid);
        Assert.Equal(75.12m, bet.Roll);
        Assert.Equal(49.5m, bet.Chance);
        Assert.True(bet.High);
        Assert.Equal(0.00000098m, bet.Profit);
        Assert.Equal(42, bet.Nonce);
        Assert.Equal("client-seed", bet.ClientSeed);
        Assert.Equal("server-hash", bet.ServerHash);
        Assert.Equal(11, site.Stats.Bets);
        Assert.Equal(5, site.Stats.Wins);
        Assert.Equal(1.499999m, site.Stats.Balance);
    }

    [Fact]
    public async Task PlaceDiceBet_ALoss_CountsALoss()
    {
        client.On(HttpMethod.Post, "bet/place", BetResult("49.5", "80", "-0.00000100", "lose"));
        await LogIn();

        DiceBet? bet = await site.PlaceDiceBet(new PlaceDiceBet(0.000001m, false, 49.5m));

        Assert.NotNull(bet);
        Assert.Equal(7, site.Stats.Losses);
        Assert.Equal(4, site.Stats.Wins);
    }

    [Fact]
    public async Task PlaceDiceBet_AnErrorResponse_GivesNoBet()
    {
        client.On(HttpMethod.Post, "bet/place", """{"error":{"message":"Insufficient funds"}}""", HttpStatusCode.UnprocessableEntity);
        await LogIn();

        DiceBet? bet = await site.PlaceDiceBet(new PlaceDiceBet(5m, true, 49.5m));

        Assert.Null(bet);
        Assert.Equal(10, site.Stats.Bets);
    }

    [Fact]
    public async Task PlaceBet_GoesThroughTheDiceHandler()
    {
        client.On(HttpMethod.Post, "bet/place", BetResult("50.49", "75.12", "0.00000098", "win"));
        await LogIn();

        var bet = await site.PlaceBet(new PlaceDiceBet(0.000001m, true, 49.5m));

        Assert.IsType<DiceBet>(bet);
        Assert.Single(client.SentTo("bet/place"));
    }
}
