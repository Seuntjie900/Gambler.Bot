using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Handlers;
using Gambler.Bot.Core.Events;
using Gambler.Bot.Core.Sites;
using Gambler.Bot.Core.Tests.Code;

namespace Gambler.Bot.Core.Tests;

/// <summary>
/// Every enabled site, with every game and feature it has switched on. The rows come from
/// <see cref="SiteCatalog"/>, so there is nothing to add here for a new site.
/// These use real accounts and real money: see README.md.
/// </summary>
[TestCaseOrderer("Gambler.Bot.Core.Tests.Code.StepThenSiteOrderer", "Gambler.Bot.Core.Tests")]
public class LiveSiteTests : IClassFixture<LiveSiteFixture>
{
    readonly LiveSiteFixture _sites;

    public LiveSiteTests(LiveSiteFixture sites) => _sites = sites;

    [LiveTheory(Step = 1)]
    [MemberData(nameof(SiteCatalog.Logins), MemberType = typeof(SiteCatalog))]
    public async Task Credentials(string site, string login)
    {
        using var live = await _sites.Open(site);

        bool success = await live.LogIn(LiveAccounts.For(live.Site, login));

        Assert.Equal(LiveAccounts.LoginTests.Single(test => test.Name == login).ShouldLogIn, success);
        live.AssertNoErrors();
    }

    [LiveTheory(Step = 2)]
    [MemberData(nameof(SiteCatalog.Sites), MemberType = typeof(SiteCatalog))]
    public async Task LogsIn(string site)
    {
        var live = await _sites.LoggedIn(site);

        if (live.Site is { SupportsNormalLogin: true, SupportsBrowserLogin: true })
        {
            // the main account used the normal login, so the other one still has to be tried
            using var other = await _sites.Open(site);
            Assert.True(await other.BrowserLogIn(), other.DescribeErrors());
        }
    }

    [LiveTheory(Step = 3)]
    [MemberData(nameof(SiteCatalog.Sites), MemberType = typeof(SiteCatalog))]
    public async Task UpdatesStats(string site)
    {
        var live = await _sites.LoggedIn(site);
        bool updated = false;
        void OnUpdated(object? sender, StatsUpdatedEventArgs e) => updated = e.NewStats != null;

        live.Site.StatsUpdated += OnUpdated;
        await live.Run(live.Site.UpdateStats, "update stats");
        live.Site.StatsUpdated -= OnUpdated;

        Assert.True(updated);
        live.AssertNoErrors();
    }

    [LiveTheory(Step = 4)]
    [MemberData(nameof(SiteCatalog.Games), MemberType = typeof(SiteCatalog))]
    public async Task RefusesNegativeBet(string site, Games game)
    {
        var live = await _sites.LoggedIn(site);
        decimal before = live.Balance;

        var bet = await live.PlaceBet(BetCases.Any(game, -0.00001m));

        live.AssertRefused(bet, before, ErrorType.BetTooLow);
    }

    [LiveTheory(Step = 4)]
    [MemberData(nameof(SiteCatalog.DiceSites), MemberType = typeof(SiteCatalog))]
    public async Task RefusesImpossibleOdds(string site)
    {
        var live = await _sites.LoggedIn(site);
        foreach (decimal chance in new[] { 0m, 100m })
        {
            decimal before = live.Balance;
            var bet = await live.PlaceBet(new PlaceDiceBet(live.BetAmount, true, chance));
            live.AssertRefused(bet, before, ErrorType.InvalidBet);
        }
    }

    [LiveTheory(Step = 4)]
    [MemberData(nameof(SiteCatalog.Games), MemberType = typeof(SiteCatalog))]
    public async Task RefusesBetOverSiteMaximum(string site, Games game)
    {
        var live = await _sites.LoggedIn(site);
        decimal before = live.Balance;

        var bet = await live.PlaceBet(BetCases.Any(game, int.MaxValue));

        live.AssertRefused(bet, before, ErrorType.BalanceTooLow, ErrorType.InvalidBet);
    }

    [LiveTheory(Step = 4)]
    [MemberData(nameof(SiteCatalog.Games), MemberType = typeof(SiteCatalog))]
    public async Task RefusesBetOverBalance(string site, Games game)
    {
        var live = await _sites.LoggedIn(site);
        decimal before = live.Balance;

        var bet = await live.PlaceBet(BetCases.Any(game, Math.Max(before * 1.1m, live.BetAmount)));

        live.AssertRefused(bet, before, ErrorType.BalanceTooLow);
    }

    [LiveTheory(Step = 4)]
    [MemberData(nameof(SiteCatalog.Games), MemberType = typeof(SiteCatalog))]
    public async Task ZeroBetIsFreeOrRefused(string site, Games game)
    {
        var live = await _sites.LoggedIn(site);
        decimal before = live.Balance;

        var bet = await live.PlaceBet(BetCases.Any(game, 0));

        if (bet == null)
        {
            live.AssertRefused(bet, before, ErrorType.BetTooLow);
            return;
        }
        live.AssertNoErrors();
        Assert.Equal(0, bet.TotalAmount);
        Assert.Equal(0, bet.Profit);
        Assert.Equal(before, live.Balance, 8);
    }

    [LiveTheory(Step = 5)]
    [MemberData(nameof(SiteCatalog.ValidBets), MemberType = typeof(SiteCatalog))]
    public async Task PlacesBet(string site, Games game, string bet)
    {
        var live = await _sites.LoggedIn(site);
        var config = live.Site.GetGameSettings(game);
        var placed = BetCases.Create(game, bet, live.BetAmount);
        decimal before = live.Balance;

        var result = await live.PlaceBet(placed);

        live.AssertNoErrors();
        Assert.NotNull(result);
        Assert.Equal(game, result.Game);
        Assert.False(string.IsNullOrEmpty(result.BetID));
        Assert.Equal(placed.Amount, result.TotalAmount);
        if (placed is PlaceDiceBet dice)
        {
            // some sites take a rounded payout rather than the chance itself
            Assert.InRange(((DiceBet)result).Chance, dice.Chance * 0.999m, dice.Chance * 1.001m);
            Assert.Equal(dice.High, ((DiceBet)result).High);
        }

        // The site's payout has to agree with what the bot makes of the roll.
        bool win = result.GetWin(config);
        Assert.Equal(win, result.IsWin);
        if (!win)
            Assert.Equal(-placed.Amount, result.Profit, 8);
        else if (game == Games.RangeDice)
            Assert.True(result.Profit > 0, $"A winning bet paid {result.Profit}.");
        else
            AssertProfit(GameHandlers.For(placed).Profit(placed, true, config), result.Profit, placed);
        Assert.Equal(before + result.Profit, live.Balance, 8);
    }

    static void AssertProfit(decimal expected, decimal actual, PlaceBet placed)
    {
        // Dice pays the exact odds, give or take the rounding of the multiplier and of the last satoshi.
        // The others round the multiplier further.
        decimal margin = placed.Amount * (placed.Game == Games.Dice ? 0.001m : 0.02m) + 0.00000001m;
        Assert.InRange(actual, expected - margin, expected + margin);
    }

    [LiveTheory(Step = 6)]
    [MemberData(nameof(SiteCatalog.Features), MemberType = typeof(SiteCatalog))]
    public async Task FeatureWorks(string site, string feature)
    {
        var live = await _sites.LoggedIn(site);
        if (!SiteCatalog.IsOn(live.Site, feature))
            Assert.Fail($"{site} switched {feature} off after logging in, so this account cannot be used to test it.");

        switch (feature)
        {
            case nameof(BaseSite.CanChangeSeed): await ResetsSeed(live); break;
            case nameof(BaseSite.CanSetClientSeed): await SetsClientSeed(live); break;
            case nameof(BaseSite.CanGetSeed): await GetsServerSeed(live); break;
            case nameof(BaseSite.CanVerify): await VerifiesBet(live); break;
            case nameof(BaseSite.AutoBank): await Banks(live); break;
            case nameof(BaseSite.AutoInvest): await Invests(live); break;
            case nameof(BaseSite.CanTip): await Tips(live); break;
            case nameof(BaseSite.AutoWithdraw): await Withdraws(live); break;
            default:
                Assert.Fail($"{site} has {feature} switched on, but there is no live test for it: add one to {nameof(FeatureWorks)}.");
                break;
        }
    }

    static async Task ResetsSeed(LiveSite live)
    {
        bool? reported = null;
        void OnFinished(object? sender, GenericEventArgs e) => reported = (reported ?? true) && e.Success;

        live.Site.OnResetSeedFinished += OnFinished;
        var seed = await live.Run(() => live.Site.ResetSeed(live.Site.GenerateNewClientSeed()), "reset the seed");
        live.Site.OnResetSeedFinished -= OnFinished;

        live.AssertNoErrors();
        Assert.NotNull(seed);
        Assert.True(reported, "The site did not report that the seed was reset.");
    }

    static async Task SetsClientSeed(LiveSite live)
    {
        string seed = live.Site.GenerateNewClientSeed();
        string result = await live.Run(() => live.Site.SetClientSeed(seed), "set the client seed");
        live.AssertNoErrors();
        Assert.Equal(seed, result);
    }

    static async Task GetsServerSeed(LiveSite live)
    {
        var bet = await PlaceAnyBet(live, live.Site.SupportedGames[0]);
        // the seed of a bet is only given out once it is no longer in use
        if (live.Site.CanChangeSeed)
            await live.Run(() => live.Site.ResetSeed(live.Site.GenerateNewClientSeed()), "reset the seed");

        string seed = await live.Run(() => live.Site.GetSeed(bet.BetID), "get the server seed");

        live.AssertNoErrors();
        Assert.False(string.IsNullOrEmpty(seed) || seed == "-1", "The site class did not return a server seed.");
    }

    static async Task VerifiesBet(LiveSite live)
    {
        // Dice stands in for the other games, whose known results belong in RollVerifierTests.
        var bet = (DiceBet)await PlaceAnyBet(live, Games.Dice);
        string? server = bet.ServerSeed;
        if (string.IsNullOrEmpty(server) && live.Site.CanChangeSeed)
            server = (await live.Run(() => live.Site.ResetSeed(live.Site.GenerateNewClientSeed()), "reset the seed"))?.PreviousServer;
        Skip.If(string.IsNullOrEmpty(server), $"{live.Site.SiteName} does not hand the bot the server seed of a bet, so a live roll cannot be verified.");

        var result = live.Site.GetLucky(server, bet.ClientSeed, (int)bet.Nonce, Games.Dice);

        Assert.Equal(bet.Roll, Assert.IsType<DiceResult>(result).Roll);
    }

    static async Task Banks(LiveSite live)
    {
        decimal amount = live.Settings.bankAmount ?? live.BetAmount;
        await MovesMoney(live, amount, "bank", () => live.Site.Bank(amount),
            handler => live.Site.OnBankFinished += handler, handler => live.Site.OnBankFinished -= handler);
    }

    static async Task Invests(LiveSite live)
    {
        decimal amount = live.Settings.investAmount ?? live.BetAmount;
        await MovesMoney(live, amount, "invest", () => live.Site.Invest(amount),
            handler => live.Site.OnInvestFinished += handler, handler => live.Site.OnInvestFinished -= handler);
    }

    static async Task Tips(LiveSite live)
    {
        string user = Required(live, live.Settings.tipUser, nameof(SiteLogins.tipUser));
        decimal amount = Required(live, live.Settings.tipAmount, nameof(SiteLogins.tipAmount));
        await MovesMoney(live, amount, "tip", () => live.Site.SendTip(user, amount),
            handler => live.Site.OnTipFinished += handler, handler => live.Site.OnTipFinished -= handler);
    }

    static async Task Withdraws(LiveSite live)
    {
        string address = Required(live, live.Settings.withdrawAddress, nameof(SiteLogins.withdrawAddress));
        decimal amount = Required(live, live.Settings.withdrawAmount, nameof(SiteLogins.withdrawAmount));
        await MovesMoney(live, amount, "withdraw", () => live.Site.Withdraw(address, amount),
            handler => live.Site.OnWithdrawalFinished += handler, handler => live.Site.OnWithdrawalFinished -= handler);
    }

    static async Task MovesMoney(LiveSite live, decimal amount, string what, Func<Task<bool>> action,
        Action<EventHandler<GenericEventArgs>> subscribe, Action<EventHandler<GenericEventArgs>> unsubscribe)
    {
        decimal before = live.Balance;
        string? failure = null;
        void OnFinished(object? sender, GenericEventArgs e)
        {
            if (!e.Success)
                failure = $"The site class reported that it failed to {what}: {e.Message}";
        }

        subscribe(OnFinished);
        bool success = await live.RunWithCode(action, what);
        unsubscribe(OnFinished);

        live.AssertNoErrors();
        Assert.True(failure == null, failure);
        Assert.True(success, $"The site class did not manage to {what}, and gave no reason.");
        await live.Run(live.Site.UpdateStats, "update stats");
        // a withdrawal can cost a fee on top
        Assert.True(Math.Round(live.Balance, 8) <= Math.Round(before - amount, 8), $"The balance went from {before} to {live.Balance} after an amount of {amount}.");
    }

    static async Task<Bet> PlaceAnyBet(LiveSite live, Games game)
    {
        var bet = await live.PlaceBet(BetCases.Any(game, live.BetAmount));
        live.AssertNoErrors();
        Assert.NotNull(bet);
        return bet;
    }

    static string Required(LiveSite live, string? value, string name) =>
        string.IsNullOrWhiteSpace(value) ? throw Missing(live, name) : value;

    static decimal Required(LiveSite live, decimal? value, string name) => value ?? throw Missing(live, name);

    static InvalidOperationException Missing(LiveSite live, string name) =>
        new($"Set \"{name}\" in the \"settings\" entry for {live.Site.SiteName} in the accounts file to test this. See README.md.");
}
