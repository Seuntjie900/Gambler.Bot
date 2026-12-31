using Gambler.Bot.Classes.Charts;

namespace Gambler.Bot.Tests;

public class StickyRangeTests
{
    [Fact]
    public void StartsWithALittleSpace()
    {
        var (min, max) = new StickyRange().Fit(0, 100, false);
        Assert.Equal(-5, min, 9);
        Assert.Equal(105, max, 9);
    }

    [Fact]
    public void StaysPutWhileTheValuesFit()
    {
        var range = new StickyRange();
        var first = range.Fit(0, 100, false);
        Assert.Equal(first, range.Fit(-4, 104, false));
        Assert.Equal(first, range.Fit(10, 90, false));
    }

    [Fact]
    public void MakesExtraRoomOnTheSideThatGrew()
    {
        var range = new StickyRange();
        range.Fit(0, 100, false);
        var (min, max) = range.Fit(0, 200, false);
        Assert.Equal(-10, min, 9);
        Assert.Equal(230, max, 9);
    }

    [Fact]
    public void FollowsValuesThatShrankALot()
    {
        var range = new StickyRange();
        range.Fit(0, 100, false);
        Assert.Equal(new StickyRange().Fit(40, 60, false), range.Fit(40, 60, false));
    }

    [Fact]
    public void FilledValuesStandOnZero()
    {
        var range = new StickyRange();
        Assert.Equal(0, range.Fit(0, 100, true).Min);
        Assert.Equal(0, range.Fit(-100, 0, true).Max);
        range.Fit(-1, 100, true);
        Assert.Equal(0, range.Fit(0, 100, true).Min);
    }

    [Fact]
    public void ResetFitsTightlyAgain()
    {
        var range = new StickyRange();
        var first = range.Fit(0, 100, false);
        range.Fit(0, 200, false);
        range.Reset();
        Assert.Equal(first, range.Fit(0, 100, false));
    }

    [Fact]
    public void SteadyGrowthMovesTheAxisOnlyNowAndThen()
    {
        var range = new StickyRange();
        var seen = new HashSet<(double, double)>();
        for (int i = 1; i <= 1000; i++)
            seen.Add(range.Fit(0, i, false));
        Assert.True(seen.Count < 60, $"moved {seen.Count} times");
    }
}
