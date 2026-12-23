using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Helpers;

namespace Gambler.Bot.Engine.Tests;

public class BetVerifierTests
{
    // the fake site rolls 50 for every seed
    static DiceBet Bet(FakeSite site, string? server = "server", string? hash = null, string? client = "client", decimal roll = 50m, string id = "1")
        => new() { Game = Games.Dice, BetID = id, Roll = roll, ClientSeed = client, ServerSeed = server, ServerHash = hash ?? site.GetHash("server") };

    static FakeSite Site() => new FakeSite().Verifiable();

    [Fact]
    public void MatchingSeeds_Verify()
    {
        FakeSite site = Site();
        Assert.Equal(BetVerification.Verified, BetVerifier.Verify(site, Bet(site)));
        Assert.Equal(BetVerification.Verified, BetVerifier.Verify(site, Bet(site, server: null), "server"));
        Assert.Equal(BetVerification.Verified, BetVerifier.Verify(site, Bet(site, hash: site.GetHash("server").ToUpperInvariant())));
    }

    [Fact]
    public void AnotherRoll_Fails()
    {
        FakeSite site = Site();
        Assert.Equal(BetVerification.Failed, BetVerifier.Verify(site, Bet(site, roll: 50.01m)));
    }

    [Fact]
    public void AnotherSeedThanCommitted_IsAHashMismatch()
    {
        FakeSite site = Site();
        Assert.Equal(BetVerification.HashMismatch, BetVerifier.Verify(site, Bet(site, server: "swapped")));
        // a hash of another kind cannot be compared
        Assert.Equal(BetVerification.Verified, BetVerifier.Verify(site, Bet(site, hash: "short")));
    }

    [Fact]
    public void MissingSeeds_AreTold()
    {
        FakeSite site = Site();
        Assert.Equal(BetVerification.SeedHidden, BetVerifier.Verify(site, Bet(site, server: null)));
        Assert.Equal(BetVerification.NoSeeds, BetVerifier.Verify(site, Bet(site, client: null)));
        Assert.Equal(BetVerification.NoSeeds, BetVerifier.Verify(site, Bet(site, server: null, hash: "")));
        Assert.Equal(BetVerification.NotSupported, BetVerifier.Verify(new FakeSite(), Bet(site)));
        Assert.Equal(BetVerification.NotSupported, BetVerifier.Verify(site, new CrashBet()));
        Assert.Equal(BetVerification.NotSupported, BetVerifier.Verify(null, Bet(site)));
    }

    sealed class Live
    {
        public Live(FakeSite site) => Verifier = new LiveBetVerifier(site, Seeds.Add, Reports.Add);
        public List<SeedDetails> Seeds { get; } = new();
        public List<string> Reports { get; } = new();
        public LiveBetVerifier Verifier { get; }
    }

    [Fact]
    public async Task Live_SeedInTheReset_ChecksTheWaitingBets()
    {
        FakeSite site = Site();
        var live = new Live(site);
        live.Verifier.Add(Bet(site, server: null));
        live.Verifier.Add(Bet(site, server: null, roll: 1m));
        Assert.Empty(live.Reports);

        await live.Verifier.SeedResetAsync(new SeedDetails { PreviousHash = site.GetHash("server"), PreviousServer = "server" });
        await live.Verifier.SeedResetAsync(new SeedDetails { ServerHash = "next" });

        Assert.Equal("server", Assert.Single(live.Seeds).ServerSeed);
        Assert.StartsWith("Warning: 1 of 2 bets", Assert.Single(live.Reports));
    }

    [Fact]
    public async Task Live_SeedFromTheSite_ChecksTheWaitingBets()
    {
        FakeSite site = Site();
        site.Seeds["7"] = "server";
        var live = new Live(site);
        live.Verifier.Add(Bet(site, server: null, id: "6"));
        live.Verifier.Add(Bet(site, server: null, id: "7"));

        await live.Verifier.SeedResetAsync(new SeedDetails { ServerHash = "next" });

        Assert.Equal((site.GetHash("server"), "server"), (Assert.Single(live.Seeds).ServerHash, live.Seeds[0].ServerSeed));
        Assert.Equal("Checked 2 bets against the revealed server seed: all match.", Assert.Single(live.Reports));
    }

    [Fact]
    public async Task Live_SeedNotGiven_SaysNothingAndRaisesNoError()
    {
        FakeSite site = Site();
        int errors = 0;
        site.Error += (_, _) => errors++;
        var live = new Live(site);
        live.Verifier.Add(Bet(site, server: null));

        await live.Verifier.SeedResetAsync(new SeedDetails { ServerHash = "next" });

        Assert.Empty(live.Seeds);
        Assert.Empty(live.Reports);
        Assert.Equal(0, errors);
        // only the background request was quiet
        site.RaiseError(ErrorType.Other, "real");
        Assert.Equal(1, errors);
    }

    [Fact]
    public void Live_SeedWithTheBet_WarnsOnce()
    {
        FakeSite site = Site();
        var live = new Live(site);
        live.Verifier.Add(Bet(site));
        Assert.Empty(live.Reports);
        live.Verifier.Add(Bet(site, roll: 1m, id: "bad"));
        live.Verifier.Add(Bet(site, roll: 1m));

        Assert.Contains("bad", Assert.Single(live.Reports));
    }

    [Fact]
    public async Task SeedReset_IsRaisedWithTheNewSeed()
    {
        FakeSite site = Site();
        SeedDetails? raised = null;
        site.SeedReset += (_, seed) => raised = seed;

        await site.ResetSeed("client");

        Assert.Equal("next", raised?.ServerHash);
    }
}
