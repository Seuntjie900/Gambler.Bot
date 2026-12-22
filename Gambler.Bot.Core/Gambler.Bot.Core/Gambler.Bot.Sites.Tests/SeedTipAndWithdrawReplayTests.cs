using Gambler.Bot.Common.Enums;
using Gambler.Bot.Core.Helpers;
using Gambler.Bot.Core.Sites;
using Gambler.Bot.Core.Sites.Classes;
using Microsoft.Extensions.Logging.Abstractions;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Gambler.Bot.Sites.Tests;

/// <summary>
/// Seeds, tips and withdrawals against canned answers. The requests are the ones the sites' own pages
/// send (read from their scripts in December 2026), so these check what the bot sends and how it
/// handles each answer, not that the live sites still work that way.
/// </summary>
public sealed class SeedTipAndWithdrawReplayTests : IDisposable
{
    const string Url = "https://site.test";

    readonly ReplaySiteClient client = new();
    readonly List<(ErrorType Type, string Message)> errors = new();
    readonly List<string> prompts = new();
    readonly List<(bool Success, string Message)> finished = new();
    readonly Dictionary<string, string> graphql = new()
    {
        ["DiceBotLogin"] = """{"data":{"user":{"id":"me","balances":[{"available":{"currency":"btc","amount":10}}],"statistic":[]}}}""",
        ["DiceBotGetBalance"] = """{"data":{"user":{"id":"me","balances":[{"available":{"currency":"btc","amount":8}}]}}}""",
        ["PublicChats"] = """{"data":{"publicChats":[{"id":"chat1","name":"en"},{"id":"chat2","name":"de"}]}}""",
        ["SendTipEmailCode"] = """{"data":{"sendTipEmailCode":true}}""",
        ["SendTip"] = """{"data":{"sendTip":{"id":"tip1","amount":2,"currency":"btc"}}}""",
        ["SendWalletWithdrawalEmail"] = """{"data":{"sendWalletWithdrawalEmail":true}}""",
        ["CreateNewWithdrawal"] = """{"data":{"createWithdrawal":{"id":"w1","amount":2,"currency":"btc","address":"a"}}}""",
    };
    BaseSite? site;

    public void Dispose() => site?.Disconnect();

    static JsonElement Body(SentRequest request) => JsonDocument.Parse(request.Body!).RootElement;

    #region Stake

    async Task<Stake> Stake(bool tfa = true, string? code = "123456")
    {
        client.On(HttpMethod.Post, "_api/graphql", request =>
        {
            string operation = Body(request).GetProperty("operationName").GetString()!;
            return new HttpResponseMessage(graphql.ContainsKey(operation) ? HttpStatusCode.OK : HttpStatusCode.NotFound)
            {
                Content = new StringContent(graphql.GetValueOrDefault(operation, "no replay for " + operation), Encoding.UTF8, "application/json")
            };
        });
        string hasTfa = tfa ? "true" : "false";
        graphql["SendTipMeta"] = $$$$"""{"data":{"user":{"id":"u2","name":"Friend"},"self":{"id":"me","hasTfaEnabled":{{{{hasTfa}}}}}}}""";
        graphql["WithdrawalUser"] = $$$$"""{"data":{"user":{"id":"me","hasTfaEnabled":{{{{hasTfa}}}}}}}""";
        Chains("btc", "btc");

        var stake = new Stake(NullLogger.Instance) { SiteClientFactory = new ReplaySiteClientFactory(client) };
        site = stake;
        stake.Error += (_, e) => errors.Add((e.Type, e.Message));
        stake.LoginFinished += (_, _) => { }; // BaseSite only records the login when something listens
        stake.OnTipFinished += (_, e) => finished.Add((e.Success, e.Message));
        stake.OnWithdrawalFinished += (_, e) => finished.Add((e.Success, e.Message));
        stake.OnBrowserBypassRequired += _ => Task.FromResult(new BrowserConfig
        {
            Cookies = new CookieContainer(),
            Headers = new Dictionary<string, string>(),
            UserAgent = "test"
        });
        stake.OnCodeRequired = prompt => { prompts.Add(prompt); return Task.FromResult(code)!; };
        Assert.True(await stake.LogIn(Url, new[] { new LoginParamValue { Param = stake.StaticLoginParams[0], Value = "key" } }));
        return stake;
    }

    void Chains(string currency, params string[] names) => graphql["WithdrawalCurrencySettings"] =
        JsonSerializer.Serialize(new { data = new { getCurrencySettings = new[] { new { currency, chains = names.Select(name => new { name }) } } } });

    JsonElement[] Sent(string operation) => client.SentTo("_api/graphql").Select(Body)
        .Where(body => body.GetProperty("operationName").GetString() == operation)
        .Select(body => body.GetProperty("variables")).ToArray();

    void AssertFailed(ErrorType type, string operation, string message)
    {
        Assert.Empty(Sent(operation));
        Assert.Equal(type, Assert.Single(errors).Type);
        Assert.Contains(message, errors[0].Message);
        Assert.Equal((false, errors[0].Message), Assert.Single(finished));
    }

    [Fact]
    public async Task Stake_Tip_With2fa_SendsTheCode()
    {
        Stake stake = await Stake();

        Assert.True(await stake.SendTip(" friend ", 2));

        JsonElement tip = Assert.Single(Sent("SendTip"));
        Assert.Equal(("u2", "chat1", "btc", "123456"), (tip.GetProperty("userId").GetString(), tip.GetProperty("chatId").GetString(),
            tip.GetProperty("currency").GetString(), tip.GetProperty("tfaToken").GetString()));
        Assert.Equal(2m, tip.GetProperty("amount").GetDecimal());
        Assert.False(tip.TryGetProperty("emailCode", out _));
        Assert.Empty(Sent("SendTipEmailCode"));
        Assert.Contains("2 BTC to Friend", Assert.Single(prompts));
        Assert.True(Assert.Single(finished).Success);
        Assert.Empty(errors);
    }

    [Fact]
    public async Task Stake_Tip_Without2fa_AsksForAnEmailedCodeForTheSameTip()
    {
        Stake stake = await Stake(tfa: false);

        Assert.True(await stake.SendTip("Friend", 2));

        JsonElement email = Assert.Single(Sent("SendTipEmailCode"));
        JsonElement tip = Assert.Single(Sent("SendTip"));
        foreach (string field in new[] { "userId", "chatId", "currency", "amount" })
            Assert.Equal(email.GetProperty(field).ToString(), tip.GetProperty(field).ToString());
        Assert.Equal("123456", tip.GetProperty("emailCode").GetString());
        Assert.False(tip.TryGetProperty("tfaToken", out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Stake_WithoutACode_NothingIsSent(string? code)
    {
        Stake stake = await Stake(code: code);
        Assert.False(await stake.SendTip("Friend", 2));
        AssertFailed(ErrorType.Tip, "SendTip", "No code was entered");
    }

    [Fact]
    public async Task Stake_NowhereToAskForACode_NothingIsSentOrEmailed()
    {
        Stake stake = await Stake(tfa: false);
        stake.OnCodeRequired = null;
        Assert.False(await stake.Withdraw("bc1address", 2));
        AssertFailed(ErrorType.Withdrawal, "CreateNewWithdrawal", "nowhere to ask");
        Assert.Empty(Sent("SendWalletWithdrawalEmail"));
    }

    [Theory]
    [InlineData("""{"data":{"user":null,"self":{"id":"me","hasTfaEnabled":true}}}""", "no user called Friend")]
    [InlineData("""{"data":{"user":{"id":"u3","name":"Friend2"},"self":{"id":"me","hasTfaEnabled":true}}}""", "no user called Friend")]
    [InlineData("""{"data":{"user":{"id":"me","name":"Friend"},"self":{"id":"me","hasTfaEnabled":true}}}""", "cannot tip yourself")]
    public async Task Stake_Tip_WrongRecipient_NothingIsSent(string users, string message)
    {
        Stake stake = await Stake();
        graphql["SendTipMeta"] = users;
        Assert.False(await stake.SendTip("Friend", 2));
        AssertFailed(ErrorType.Tip, "SendTip", message);
        Assert.Empty(prompts);
    }

    [Fact]
    public async Task Stake_Tip_Refused_ReportsTheSitesReason()
    {
        Stake stake = await Stake();
        graphql["SendTip"] = """{"errors":[{"message":"Invalid token.","errorType":"tfaInvalid"}],"data":null}""";
        Assert.False(await stake.SendTip("Friend", 2));
        Assert.Equal((ErrorType.Tip, "Invalid token."), Assert.Single(errors));
    }

    [Theory]
    [InlineData("<html>gateway timeout</html>")]
    [InlineData("""{"data":{"sendTip":null}}""")]
    public async Task Stake_Tip_Unconfirmed_WarnsThatItMightHaveGoneThrough(string answer)
    {
        Stake stake = await Stake();
        graphql["SendTip"] = answer;
        Assert.False(await stake.SendTip("Friend", 2));
        Assert.Contains("might have gone through", Assert.Single(errors).Message);
        Assert.Single(Sent("SendTip")); // never retried
    }

    [Theory]
    [InlineData("bc1address", "btc", "bc1address", "btc")]
    [InlineData("TRX:Taddress", "trx", "Taddress", "eth", "trx")]
    [InlineData("bitcoincash:qaddress", "bch", "bitcoincash:qaddress", "bch")]
    [InlineData("raddress:42", "xrp", "raddress:42", "xrp")] // with a destination tag
    public async Task Stake_Withdraw_UsesTheRightChain(string address, string chain, string sentAddress, params string[] chains)
    {
        Stake stake = await Stake();
        Chains("btc", chains);

        Assert.True(await stake.Withdraw(address, 2));

        JsonElement sent = Assert.Single(Sent("CreateNewWithdrawal"));
        Assert.Equal((chain, sentAddress, "123456"), (sent.GetProperty("chain").GetString(), sent.GetProperty("address").GetString(), sent.GetProperty("tfaToken").GetString()));
        Assert.Equal(2m, sent.GetProperty("amount").GetDecimal());
        Assert.Contains($"on {chain} to {sentAddress}", Assert.Single(prompts));
        Assert.Equal(8m, stake.Stats.Balance);
        Assert.Empty(errors);
    }

    [Theory]
    [InlineData("0xaddress", "several chains")]
    [InlineData("sol:address", "several chains")]
    [InlineData("eth:", "needs an address")]
    [InlineData("", "needs an address")]
    public async Task Stake_Withdraw_UnclearDestination_NothingIsSent(string address, string message)
    {
        Stake stake = await Stake();
        Chains("btc", "eth", "trx");
        Assert.False(await stake.Withdraw(address, 2));
        AssertFailed(ErrorType.Withdrawal, "CreateNewWithdrawal", message);
        Assert.Empty(prompts);
    }

    [Fact]
    public async Task Stake_Withdraw_Without2fa_EmailsACodeForTheSameWithdrawal()
    {
        Stake stake = await Stake(tfa: false);
        Assert.True(await stake.Withdraw("bc1address", 2));
        JsonElement email = Assert.Single(Sent("SendWalletWithdrawalEmail"));
        JsonElement sent = Assert.Single(Sent("CreateNewWithdrawal"));
        foreach (string field in new[] { "address", "chain", "currency", "amount" })
            Assert.Equal(email.GetProperty(field).ToString(), sent.GetProperty(field).ToString());
        Assert.Equal("123456", sent.GetProperty("emailCode").GetString());
    }

    [Theory]
    [InlineData("""{"data":{"serverSeedByHash":{"id":"s","seed":"the-seed","active":false}}}""", "the-seed", null)]
    [InlineData("""{"data":{"serverSeedByHash":{"id":"s","seed":null,"active":true}}}""", null, "still in use")]
    [InlineData("""{"errors":[{"message":"ServerSeed cannot be found or is unavailable."}],"data":{"serverSeedByHash":null}}""", null, "cannot be found")]
    public async Task Stake_GetSeed_LooksUpTheBetsSeedByHash(string answer, string? expected, string? error)
    {
        Stake stake = await Stake();
        graphql["BetSeed"] = """{"data":{"bet":{"id":"house:1","bet":{"id":"b1","serverSeed":{"seedHash":"the-hash","seed":null}}}}}""";
        graphql["serverSeedByHash"] = answer;

        Assert.Equal(expected, await stake.GetSeed("b1"));

        Assert.Equal("b1", Sent("BetSeed").Single().GetProperty("betId").GetString());
        Assert.Equal("the-hash", Sent("serverSeedByHash").Single().GetProperty("hash").GetString());
        if (error == null)
            Assert.Empty(errors);
        else
            Assert.Contains(error, Assert.Single(errors).Message);
    }

    [Fact]
    public async Task Stake_GetSeed_UnknownBet_Fails()
    {
        Stake stake = await Stake();
        graphql["BetSeed"] = """{"data":{"bet":null}}""";
        Assert.Null(await stake.GetSeed("nope"));
        Assert.Contains("no server seed for bet nope", Assert.Single(errors).Message);
    }

    #endregion

    #region WolfBet

    async Task<WolfBet> WolfBet()
    {
        client.On(HttpMethod.Get, "user/balances", """{"user":{"login":"tester"},"balances":[{"amount":"1","currency":"btc"}]}""");
        client.On(HttpMethod.Get, "user/stats/bets", """{"dice":{}}""");
        var wolf = new WolfBet(NullLogger.Instance) { SiteClientFactory = new ReplaySiteClientFactory(client) };
        site = wolf;
        wolf.Error += (_, e) => errors.Add((e.Type, e.Message));
        Assert.True(await wolf.LogIn(Url, new[] { new LoginParamValue { Param = wolf.StaticLoginParams[0], Value = "key" } }));
        return wolf;
    }

    [Fact]
    public async Task WolfBet_SetClientSeed_SendsItAndReturnsTheSitesAnswer()
    {
        WolfBet wolf = await WolfBet();
        client.On(HttpMethod.Post, "user/seed/refresh", """{"seed":"my-client_seed1"}""");

        Assert.Equal("my-client_seed1", await wolf.SetClientSeed("my-client_seed1"));

        Assert.Equal("my-client_seed1", Body(client.SentTo("user/seed/refresh").Single()).GetProperty("client_seed").GetString());
        Assert.Empty(errors);
    }

    [Theory]
    [InlineData("tooshort1")]
    [InlineData("has spaces in it")]
    [InlineData("ends-in-newline\n")]
    public async Task WolfBet_SetClientSeed_BreakingTheSitesRules_IsNotSent(string seed)
    {
        WolfBet wolf = await WolfBet();
        Assert.Null(await wolf.SetClientSeed(seed));
        Assert.Empty(client.SentTo("user/seed/refresh"));
        Assert.Equal(ErrorType.ResetSeed, Assert.Single(errors).Type);
    }

    [Theory]
    [InlineData("""{"error":"nope"}""", HttpStatusCode.UnprocessableEntity)]
    [InlineData("<html>", HttpStatusCode.OK)]
    public async Task WolfBet_SetClientSeed_Refused_Fails(string answer, HttpStatusCode status)
    {
        WolfBet wolf = await WolfBet();
        client.On(HttpMethod.Post, "user/seed/refresh", answer, status);
        Assert.Null(await wolf.SetClientSeed("my-client-seed"));
        Assert.Equal(ErrorType.ResetSeed, Assert.Single(errors).Type);
    }

    [Fact]
    public async Task WolfBet_ResetSeed_OnlyChangesTheClientSeedIfGivenOne()
    {
        WolfBet wolf = await WolfBet();
        client.On(HttpMethod.Get, "game/seed/refresh", """{"server_seed_hashed":"hash"}""");
        client.On(HttpMethod.Post, "user/seed/refresh", """{"seed":"my-client-seed"}""");

        Assert.NotNull(await wolf.ResetSeed());
        Assert.Empty(client.SentTo("user/seed/refresh"));

        Assert.Equal("my-client-seed", (await wolf.ResetSeed("my-client-seed"))!.ClientSeed);
        Assert.Empty(errors);
    }

    [Fact]
    public void WolfBet_GeneratedClientSeeds_FollowTheSitesRules()
    {
        string seed = new WolfBet(NullLogger.Instance).GenerateNewClientSeed();
        Assert.Matches("^[A-Za-z0-9]{20}$", seed);
    }

    #endregion

    #region Bitvest

    readonly Queue<string> answers = new();
    string recipient = """{"success":true,"recipient_token":"r1"}""";

    static Dictionary<string, string> Form(SentRequest request) => request.Body!.Split('&').Select(pair => pair.Split('='))
        .ToDictionary(pair => WebUtility.UrlDecode(pair[0]), pair => WebUtility.UrlDecode(pair[1]));

    Dictionary<string, string>[] Actions(string act) => client.SentTo("action.php").Select(Form).Where(form => form["act"] == act).ToArray();

    async Task<Bitvest> Bitvest(string? code = "4321")
    {
        const string account = """
            {"data":{"session_token":"t","balance":"1","token_balance":"1","self_total_bets_dice":"0"},
             "account":{"secret":"s"},"rate_limits":[1],"tip":{"enabled":true}}
            """;
        client.On(HttpMethod.Post, "login.php", account);
        client.On(HttpMethod.Post, "update.php", account);
        var bitvest = new Bitvest(NullLogger.Instance) { SiteClientFactory = new ReplaySiteClientFactory(client) };
        site = bitvest;
        bitvest.Error += (_, e) => errors.Add((e.Type, e.Message));
        bitvest.OnTipFinished += (_, e) => finished.Add((e.Success, e.Message));
        bitvest.OnWithdrawalFinished += (_, e) => finished.Add((e.Success, e.Message));
        bitvest.OnCodeRequired = prompt => { prompts.Add(prompt); return Task.FromResult(code)!; };
        client.On(HttpMethod.Post, "action.php", request =>
        {
            string act = Form(request)["act"];
            string answer = act == "tip_recipient" ? recipient : answers.Count > 1 ? answers.Dequeue() : answers.Peek();
            return new HttpResponseMessage { Content = new StringContent(answer) };
        });
        Assert.True(await bitvest.LogIn(Url, bitvest.StaticLoginParams.Select(p => new LoginParamValue { Param = p, Value = "x" }).ToArray()));
        return bitvest;
    }

    // the fields as they are on the site's result page
    static string ResultPage(string seed, string type) => $"""
        <form class='validation' data-id='1000000' data-bits=''>
        <input class='user_seed' type='text' value='the-player-seed|1'><br>
        <input class='server_seed' type='text' value='{seed}'>
        <input type='hidden' class='server_seed_type' value='{type}'>
        </form>
        """;

    [Theory]
    [InlineData("seed", "abc123", null)]
    [InlineData("hash", null, "still in use")]
    public async Task Bitvest_GetSeed_ReadsTheResultPage(string type, string? expected, string? error)
    {
        Bitvest bitvest = await Bitvest();
        client.On(HttpMethod.Get, "results", _ => new HttpResponseMessage { Content = new StringContent(ResultPage("abc123", type)) });

        Assert.Equal(expected, await bitvest.GetSeed("1000000"));

        if (error == null)
            Assert.Empty(errors);
        else
            Assert.Contains(error, Assert.Single(errors).Message);
    }

    [Fact]
    public async Task Bitvest_GetSeed_UnknownBet_Fails()
    {
        Bitvest bitvest = await Bitvest();
        client.On(HttpMethod.Get, "results", _ => new HttpResponseMessage { Content = new StringContent("<form action='results'></form>") });
        Assert.Null(await bitvest.GetSeed("5"));
        Assert.Contains("no server seed for bet 5", Assert.Single(errors).Message);
    }

    [Fact]
    public async Task Bitvest_Tip_LooksUpTheRecipientFirst_AndReportsSuccess()
    {
        Bitvest bitvest = await Bitvest();
        answers.Enqueue("""{"success":true,"msg":"Tip sent"}""");

        Assert.True(await bitvest.SendTip(" friend ", 0.00001m));

        Assert.Equal("friend", Actions("tip_recipient").Single()["username"]);
        var tip = Actions("send_tip").Single();
        Assert.Equal(("friend", "r1", "0.00001000", "btc", "t", "s"), (tip["username"], tip["recipient_token"], tip["quantity"], tip["currency"], tip["token"], tip["secret"]));
        Assert.Equal((true, ""), Assert.Single(finished));
        Assert.Empty(errors);
        Assert.Empty(prompts);
    }

    [Theory]
    [InlineData("""{"success":false,"msg":"User does not exist"}""", "User does not exist")]
    [InlineData("""{"success":false}""", "no user called friend")]
    [InlineData("<html>", "before the tip was sent")]
    public async Task Bitvest_Tip_UnknownRecipient_NothingIsSent(string answer, string message)
    {
        Bitvest bitvest = await Bitvest();
        recipient = answer;
        Assert.False(await bitvest.SendTip("friend", 1));
        Assert.Empty(Actions("send_tip"));
        Assert.Contains(message, Assert.Single(errors).Message);
        Assert.False(Assert.Single(finished).Success);
    }

    [Fact]
    public async Task Bitvest_Withdraw_ReportsSuccess()
    {
        Bitvest bitvest = await Bitvest();
        answers.Enqueue("""{"success":true,"msg":"ok"}""");
        Assert.True(await bitvest.Withdraw("bc1address", 0.002m));
        var sent = Actions("withdraw").Single();
        Assert.Equal(("bc1address", "0.00200000", "btc", "x"), (sent["address"], sent["quantity"], sent["currency"], sent["password"]));
        Assert.True(Assert.Single(finished).Success);
        Assert.Empty(errors);
    }

    [Theory]
    [InlineData("""{"success":-1,"msg":"Two-factor code required"}""", "tfa", "2FA code")]
    [InlineData("""{"success":false,"msg":"Incorrect <b>PIN</b>"}""", "pin", "PIN")]
    public async Task Bitvest_Withdraw_AsksForAMissingCodeAndSendsItAgain(string refusal, string field, string asked)
    {
        Bitvest bitvest = await Bitvest();
        answers.Enqueue(refusal);
        answers.Enqueue("""{"success":true}""");
        Assert.True(await bitvest.Withdraw("bc1address", 0.002m));
        Assert.Equal(new[] { "", "4321" }, Actions("withdraw").Select(form => form[field]));
        Assert.Contains(asked, Assert.Single(prompts));
        Assert.Empty(errors);
    }

    [Theory]
    [InlineData("""{"success":-1,"msg":"Two-factor code incorrect"}""", "4321", 2, "Two-factor code incorrect")] // asks once only
    [InlineData("""{"success":-1,"msg":"Two-factor code required"}""", null, 1, "No code was entered")]
    [InlineData("""{"success":false,"msg":["Insufficient <b>funds</b>"]}""", "4321", 1, "Insufficient")]
    [InlineData("""{"success":false,"msg":"x","reauth-captcha-required":true}""", "4321", 1, "has to be done on the site")]
    [InlineData("""{"msg":"?"}""", "4321", 1, "might have gone through")]
    [InlineData("<html>bad gateway</html>", "4321", 1, "might have gone through")]
    public async Task Bitvest_Withdraw_NotConfirmed_SaysWhy(string answer, string? code, int requests, string message)
    {
        Bitvest bitvest = await Bitvest(code);
        answers.Enqueue(answer);
        Assert.False(await bitvest.Withdraw("bc1address", 0.002m));
        Assert.Equal(requests, Actions("withdraw").Length);
        Assert.Equal(ErrorType.Withdrawal, Assert.Single(errors).Type);
        Assert.Contains(message, errors[0].Message);
        Assert.Equal((false, errors[0].Message), Assert.Single(finished));
    }

    #endregion
}
