using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Helpers;
using Gambler.Bot.Core.Sites;
using Gambler.Bot.Core.Sites.Classes;

namespace Gambler.Bot.Engine.Tests;

/// <summary>A dice site that answers bets the way the test says.</summary>
public sealed class FakeSite : BaseSite, iDice
{
    public FakeSite()
    {
        Stats = new SiteStats { Balance = 100m };
        CanChangeSeed = true;
        Currencies = new[] { "BTC" };
    }

    public DiceConfig DiceSettings { get; set; } = Fixtures.Dice;

    /// <summary>How the site answers a dice bet. Defaults to a win carrying the bet's GUID.</summary>
    public Func<PlaceDiceBet, FakeSite, DiceBet?> Respond { get; set; } = (bet, site) => site.Result(bet, win: true);

    /// <summary>What <see cref="BaseSite.TimeToBet"/> reports.</summary>
    public int TimeToBetMs { get; set; }

    public int BetsReceived { get; private set; }

    public Task<DiceBet> PlaceDiceBet(PlaceDiceBet bet)
    {
        BetsReceived++;
        return Task.FromResult(Respond(bet, this)!);
    }

    /// <summary>A bet result for the bet, carrying its GUID unless told otherwise.</summary>
    public DiceBet Result(PlaceDiceBet bet, bool win, string? guid = null) => new()
    {
        Guid = guid ?? bet.GUID,
        TotalAmount = bet.Amount,
        Chance = bet.Chance,
        High = bet.High,
        Roll = win ? 99m : 0m,
        IsWin = win,
        Profit = win ? bet.Amount : -bet.Amount,
    };

    /// <summary>Server seeds the site gives out, by bet id.</summary>
    public Dictionary<string, string> Seeds { get; } = new();

    /// <summary>Lets bets be verified, with every seed rolling 50.</summary>
    public FakeSite Verifiable()
    {
        CanVerify = CanGetSeed = true;
        return this;
    }

    protected override Task<SeedDetails> _ResetSeed() => Task.FromResult(new SeedDetails { ServerHash = "next" });

    protected override Task<string> _GetSeed(string BetID)
    {
        if (Seeds.TryGetValue(BetID, out string? seed))
            return Task.FromResult(seed);
        callError("The seed is still in use.", false, ErrorType.Other);
        return Task.FromResult<string>(null!);
    }

    /// <summary>Raises the site's error event, as a real site does when something goes wrong.</summary>
    public void RaiseError(ErrorType type, string message) => callError(message, false, type);

    public override int _TimeToBet(PlaceBet BetDetails) => TimeToBetMs;

    protected override Task<bool> _Login(LoginParamValue[] LoginParams) => Task.FromResult(true);
    protected override Task<bool> _BrowserLogin() => Task.FromResult(true);
    protected override void _Disconnect() { }
    public override void SetProxy(ProxyDetails ProxyInfo) { }
    protected override Task<SiteStats> _UpdateStats() => Task.FromResult(Stats);
    protected override IGameResult _GetLucky(string ServerSeed, string ClientSeed, int Nonce, Games Game) => new DiceResult { Roll = 50m };
}
