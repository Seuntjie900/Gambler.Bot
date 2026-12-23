using Gambler.Bot.Classes;

namespace Gambler.Bot.Tests;

public class EmergencyStopTests
{
    const short Down = short.MinValue, Tapped = 1;
    readonly Dictionary<int, short> keys = new() { [0x10] = 0, [0x11] = 0, [0x53] = 0 };
    bool running = true;
    int stops;

    EmergencyStop Create() => new(() => running, () => stops++, key => keys[key]);

    [Theory]
    [InlineData(Down, Down, Down, 1)]
    [InlineData(Down, Down, Tapped, 1)]
    [InlineData(Down, 0, Down, 0)]
    [InlineData(0, Down, Down, 0)]
    [InlineData(Down, Down, 0, 0)]
    [InlineData(Tapped, Down, Down, 0)]
    public void Stops_OnlyWithAllThreeKeys(short shift, short control, short s, int expected)
    {
        using var stop = Create();
        stop.Poll();

        (keys[0x10], keys[0x11], keys[0x53]) = (shift, control, s);
        stop.Poll();

        Assert.Equal(expected, stops);
    }

    [Fact]
    public void NotRunning_DoesNothing_AndAnEarlierTapDoesNotCount()
    {
        using var stop = Create();
        running = false;
        (keys[0x10], keys[0x11], keys[0x53]) = (Down, Down, Tapped);
        stop.Poll();
        running = true;
        stop.Poll(); // the tap was before the start
        keys[0x53] = 0;
        stop.Poll();

        Assert.Equal(0, stops);
    }
}

public class StrategyFolderTests
{
    [Fact]
    public void Files_ListsSettingsFilesByName()
    {
        string folder = Directory.CreateTempSubdirectory("gambler-bot-test").FullName;
        try
        {
            foreach (string file in new[] { "b.json", "A.JSON", "c.betset", "notes.txt" })
                File.WriteAllText(Path.Combine(folder, file), "");
            Directory.CreateDirectory(Path.Combine(folder, "sub.json"));

            Assert.Equal(new[] { "A.JSON", "b.json", "c.betset" }, Gambler.Bot.Classes.Strategies.StrategyFolder.Files(folder));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
        Assert.Empty(Gambler.Bot.Classes.Strategies.StrategyFolder.Files(folder));
        Assert.Empty(Gambler.Bot.Classes.Strategies.StrategyFolder.Files(null));
    }
}
