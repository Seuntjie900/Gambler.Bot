using Gambler.Bot.Classes;

namespace Gambler.Bot.Tests;

public class ScriptCurrencyTests
{
    static readonly string[] Currencies = { "btc", "eth", "ltc" };

    [Theory]
    [InlineData("btc", true)] // the first one was once refused
    [InlineData("eth", true)]
    [InlineData("ltc", true)]
    [InlineData("BTC", false)]
    [InlineData("doge", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void OnlyTheSitesOwnCurrencies(string? currency, bool offered)
        => Assert.Equal(offered, ScriptCurrency.IsOffered(Currencies, currency));

    [Fact]
    public void ASiteWithoutCurrenciesOffersNone() => Assert.False(ScriptCurrency.IsOffered(null, "btc"));
}
