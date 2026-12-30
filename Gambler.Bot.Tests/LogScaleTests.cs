using Gambler.Bot.Classes.Charts;

namespace Gambler.Bot.Tests;

public class LogScaleTests
{
    [Fact]
    public void ZeroIsTheFootAndOneIsAboveIt()
    {
        Assert.Equal(0, LogScale.Position(0));
        Assert.True(LogScale.Position(1) > 0.25);
    }

    [Fact]
    public void EveryFactorOfTenIsEquallyFar()
    {
        Assert.Equal(1, LogScale.Position(10) - LogScale.Position(1), 9);
        Assert.Equal(1, LogScale.Position(10000) - LogScale.Position(1000), 9);
    }

    [Fact]
    public void ShortAxisAlsoLabelsTwoAndFive() =>
        Assert.Equal(new double[] { 1, 2, 5, 10, 20 }, LogScale.Ticks(LogScale.Position(30)));

    [Fact]
    public void LongAxisLabelsPowersOfTen() =>
        Assert.Equal(new double[] { 1, 10, 100, 1000 }, LogScale.Ticks(LogScale.Position(5000)));
}
