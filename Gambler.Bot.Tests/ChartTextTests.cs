using Gambler.Bot.Classes.Charts;

namespace Gambler.Bot.Tests;

public class ChartTextTests
{
    [Theory]
    [InlineData("Win rate (last 100 bets)")]
    [InlineData("-0.5")]
    [InlineData("जीत दर (पिछले 100 दाँव)")]
    [InlineData("胜率")]
    public void LeftToRightTextStaysAsItIs(string text) => Assert.Equal(text, ChartText.ForPlot(text));

    [Theory]
    [InlineData("آخر 100 رهان", "آخر 001 رهان")]
    [InlineData("12 فوز", "21 فوز")]
    [InlineData("ربح -1,234.5%", "ربح %5.432,1-")]
    [InlineData("(100)فوز", "(001)فوز")]
    public void NumbersAreTurnedRoundInRightToLeftText(string text, string expected) => Assert.Equal(expected, ChartText.ForPlot(text));

    [Theory]
    [InlineData("Profit", false)]
    [InlineData("Прибыль", false)]
    [InlineData("Lợi nhuận", false)]
    [InlineData("利益", false)]
    [InlineData("الربح", true)]
    [InlineData("लाभ", true)]
    [InlineData("இலாபம்", true)]
    public void OnlyJoinedScriptsNeedShaping(string text, bool expected) => Assert.Equal(expected, ChartText.NeedsShaping(text));
}
