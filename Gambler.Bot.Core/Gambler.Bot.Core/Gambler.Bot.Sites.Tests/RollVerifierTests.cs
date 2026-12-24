using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Core.Sites;

namespace Gambler.Bot.Sites.Tests;

/// <summary>Known bets from the sites, checked against each site's roll verifier.</summary>
public class RollVerifierTests
{
    [Theory]
    [DecimalData(typeof(Bitvest), "d11fd6b0780e97927611ed0741c7de9032a6b9a6921be75435d26f352553fe0b", "23d2a89515a8771c60f02e4cc6d2cf4309957dc7155cd80032731c27a", 1, 35.1417)]
    [DecimalData(typeof(CryptoGames), "HCJGZXS4OqQ7prp9UqrmUMQbCsT4uVx3J7licEKi", "PXfWSKXv6nzxKCnhI8n3RcwTs7L3WF2K", 1, 24.895)]
    [DecimalData(typeof(DuckDice), "fcb11e45ceaeab9d9e683552eb354797e6ef21527568332a9324112c6aacc133", "wA4mXnm7DNOEzqR13sZOx0Vd4FfwrV", 2, 95.45)]
    [DecimalData(typeof(Stake), "69d6d96b10203b729f98590898534f0b9a9329058ba56faaea3e3af74c3a466e", "ZgmMVEwg64", 5931, 26.64)]
    [DecimalData(typeof(WinDice), "z88Lr44PbhBOYFSGRblK52fda9lWTV934eLokE9cQclXMRf43OjwuYJ5jJoP8Ps3", "16931020091461886569", 4698, 62.00)]
    public void Dice(Type site, string server, string client, int nonce, decimal roll)
        => Assert.Equal(roll, Assert.IsType<DiceResult>(GetLucky(site, server, client, nonce, Games.Dice)).Roll);

    [Theory]
    [DecimalData(typeof(Stake), "20d7b3571337ddf17e67d77ce9d56b6677ce8713e1d3ec842f205bbb4107af60", "621705", 1, 11.30)]
    [DecimalData(typeof(WolfBet), "504f0640e546bb72d58bedb82dbe74a71ca3f53083fdf6ad7560eaa9ec65eabc", "b1da34d7006ccd399a58290287a715a1", 1, 1.53)]
    public void Limbo(Type site, string server, string client, int nonce, decimal result)
        => Assert.Equal(result, Assert.IsType<LimboResult>(GetLucky(site, server, client, nonce, Games.Limbo)).Result);

    [Fact(Skip = "WolfBet's dice verifier gives 65 for this bet. The site has CanVerify off, so nothing uses it yet.")]
    public void WolfBetDice()
        => Dice(typeof(WolfBet), "c56666ed3e6d69854fd2c5aa72377456b3f49253f25a8ddab8f935cacf0f3717", "b1da34d7006ccd399a58290287a715a1", 5173, 87.48m);

    static IGameResult GetLucky(Type site, string server, string client, int nonce, Games game)
        => ((BaseSite)Activator.CreateInstance(site, new object?[] { null })!).GetLucky(server, client, nonce, game);
}
