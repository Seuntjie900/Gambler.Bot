using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.HiLo;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.RangeDice;
using Gambler.Bot.Common.Games.Twist;

namespace Gambler.Bot.Core.Tests.Code;

/// <summary>The bets placed on each game, by a name that shows up in the test's name.</summary>
public static class BetCases
{
    const string Missing = "no bets written for this game";

    static readonly Dictionary<Games, Dictionary<string, Func<decimal, PlaceBet>>> Cases = new()
    {
        [Games.Dice] = Rolls((amount, high, chance) => new PlaceDiceBet(amount, high, chance)),
        [Games.Twist] = Rolls((amount, high, chance) => new PlaceTwistBet(amount, high, chance)),
        [Games.Limbo] = new()
        {
            ["1.5x"] = amount => new PlaceLimboBet(amount, 1.5m),
            ["2x"] = amount => new PlaceLimboBet(amount, 2m),
            ["10x"] = amount => new PlaceLimboBet(amount, 10m),
        },
        [Games.Crash] = new()
        {
            ["1.1x"] = amount => new PlaceCrashBet(1.1m, amount),
            ["2x"] = amount => new PlaceCrashBet(2m, amount),
        },
        [Games.HiLo] = new()
        {
            ["high, 6 ranks"] = amount => new PlaceHiLoBet(amount, true, HiLoCards.Chance(6)),
            ["low, 6 ranks"] = amount => new PlaceHiLoBet(amount, false, HiLoCards.Chance(6)),
            ["high, 10 ranks"] = amount => new PlaceHiLoBet(amount, true, HiLoCards.Chance(10)),
        },
        [Games.RangeDice] = new()
        {
            ["in 25-75"] = amount => new PlaceRangeDiceBet(RangeDiceType.In, amount, 25, 75),
            ["out 25-75"] = amount => new PlaceRangeDiceBet(RangeDiceType.Out, amount, 25, 75),
            ["double 10-30, 60-80"] = amount => new PlaceRangeDiceBet(RangeDiceType.Double, amount, 10, 30, 60, 80),
        },
    };

    static Dictionary<string, Func<decimal, PlaceBet>> Rolls(Func<decimal, bool, decimal, PlaceBet> create) =>
        new (decimal Chance, bool High)[]
        {
            (5, true), (15, false), (25, true), (35, false), (49.5m, true),
            (49.5m, false), (65, false), (75, true), (85, false), (95, true),
        }.ToDictionary(
            bet => FormattableString.Invariant($"{(bet.High ? "high" : "low")} {bet.Chance}%"),
            bet => (Func<decimal, PlaceBet>)(amount => create(amount, bet.High, bet.Chance)));

    /// <summary>The names of the bets for a game. A game without any gets a row that fails, rather than going untested.</summary>
    public static IEnumerable<string> For(Games game, IGameConfig? config) =>
        Cases.TryGetValue(game, out var bets)
            ? bets.Keys.Where(name => !name.StartsWith("double") || config is RangeDiceConfig { SupportsDouble: true })
            : new[] { Missing };

    public static PlaceBet Create(Games game, string name, decimal amount)
    {
        if (!Cases.TryGetValue(game, out var bets))
            Assert.Fail($"{game} is enabled but has no bets to test it with: add some to {nameof(BetCases)}.");
        return bets![name](amount);
    }

    /// <summary>A bet near even odds, for tests where the outcome does not matter.</summary>
    public static PlaceBet Any(Games game, decimal amount) => game is Games.Dice or Games.Twist
        ? Create(game, "high 49.5%", amount)
        : Create(game, For(game, null).First(), amount);
}
