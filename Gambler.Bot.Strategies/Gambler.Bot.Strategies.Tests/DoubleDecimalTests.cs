using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gambler.Bot.Strategies.Tests;

/// <summary>Amounts that pass through a double, as every number in a script does, must stay what was written.</summary>
public sealed class DoubleDecimalTests : IDisposable
{
    readonly string file = Path.GetTempFileName();

    public void Dispose() => File.Delete(file);

    [Theory]
    [InlineData(0.1, "0.1")]
    [InlineData(98.99, "98.99")]
    [InlineData(0.000001, "0.000001")]
    [InlineData(-0.00000001, "-0.00000001")]
    [InlineData(1766489580123.456, "1766489580123.46")] // 15 digits, as before .NET 11
    [InlineData(0.1 + 0.2, "0.3")]
    [InlineData(33, "33")]
    [InlineData(0, "0")]
    public void FromDouble_GivesTheNumberAsWritten(double value, string expected)
        => Assert.Equal(expected, DoubleDecimal.FromDouble(value).ToString(System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void FromDouble_ThatDoesNotFit_Throws()
    {
        Assert.Throws<OverflowException>(() => DoubleDecimal.FromDouble(double.NaN));
        Assert.Throws<OverflowException>(() => DoubleDecimal.FromDouble(1e40));
    }

    [Fact]
    public void Clean_RepairsCasts_AndLeavesOtherDecimalsAlone()
    {
        double written = 0.000001;
        Assert.Equal(0.000001m, DoubleDecimal.Clean((decimal)written));

        foreach (decimal value in new[] { 0.1m, 1m / 3m, 0.123456789012345678m, 12345678901234567.12345678m, 4503599627370497m, -2.50m, decimal.MaxValue })
            Assert.Equal(value, DoubleDecimal.Clean(value));
    }

    public static TheoryData<string, string> Scripts => new()
    {
        { "lua", "function Reset()\n NextBet.Amount = 0.000001\n NextBet.Chance = 98.99\n Tip('x', 0.1)\nend" },
        { "lua-variables", "nextbet = 0.000001\nchance = 98.99\nbethigh = true\nTip('x', 0.1)" },
        { "js", "function Reset() { NextBet.Amount = 0.000001; NextBet.Chance = 98.99; Tip('x', 0.1); }" },
        { "python", "def Reset():\n  NextBet.Amount = 0.000001\n  NextBet.Chance = 98.99\n  Tip('x', 0.1)\n" },
        { "cs", "void Reset() { double a = 0.000001, c = 98.99, t = 0.1; var b = (Gambler.Bot.Common.Games.Dice.PlaceDiceBet)NextBet; b.Amount = (decimal)a; b.Chance = (decimal)c; Tip(\"x\", (decimal)t); }" },
    };

    [Theory]
    [MemberData(nameof(Scripts))]
    public void AScriptsNumbers_ReachTheBetAsWritten(string language, string script)
    {
        File.WriteAllText(file, script);
        var errors = new List<string>();
        decimal tip = 0;
        BaseStrategy strategy = language switch
        {
            "js" => new ProgrammerJS(NullLogger.Instance),
            "python" => new ProgrammerPython(NullLogger.Instance),
            "cs" => new ProgrammerCS(NullLogger.Instance),
            _ => new ProgrammerLUA(NullLogger.Instance),
        };
        var mode = (IProgrammerMode)strategy;
        mode.FileName = file;
        mode.OnScriptError += (_, e) => errors.Add(e.Message);
        mode.OnTip += (_, e) => tip = e.Amount;
        mode.CreateRuntime();
        mode.UpdateSite(new SiteDetails { name = "site", Currencies = new[] { "btc" } }, "btc");
        mode.LoadScript();

        var bet = Assert.IsType<PlaceDiceBet>(strategy.RunReset(Games.Dice));

        Assert.Empty(errors);
        Assert.Equal((0.000001m, 98.99m, 0.1m), (bet.Amount, bet.Chance, tip));
    }
}
