using System.Text;
using Gambler.Bot.ScriptLibrary;
using Gambler.Bot.Strategies.Strategies.Abstractions;

namespace Gambler.Bot.Tests;

public sealed class DownloadedScriptsTests : IDisposable
{
    readonly string folder = Path.Combine(Path.GetTempPath(), "gb-scripts-" + Guid.NewGuid().ToString("N"));
    string ListFile => Path.Combine(folder, "list.json");
    DownloadedScripts Open() => new(Path.Combine(folder, "Scripts"), ListFile);

    public DownloadedScriptsTests() => Directory.CreateDirectory(folder);
    public void Dispose() => Directory.Delete(folder, true);

    static LibraryScript Script(string body = "chance = 49.5\r\n", string name = "Careful martingale", string language = "Lua", int revision = 1)
        => new(Guid.NewGuid(), name, "", "alice", language, null, null, 0, 0, DateTime.UtcNow, new LibraryVersion(Guid.NewGuid(), revision, DateTime.UtcNow), body, null);

    [Theory]
    [InlineData("Lua", ".lua")]
    [InlineData("JavaScript", ".js")]
    [InlineData("C#", ".cs")]
    [InlineData("CSharp", ".cs")]
    [InlineData("Python", ".py")]
    public void Save_KeepsEveryByte_InEveryLanguage(string language, string extension)
    {
        string body = "-- é 😀\r\nline\nlast\t";
        string path = Open().Save(Script(body, language: language));
        Assert.Equal(extension, Path.GetExtension(path));
        Assert.Equal(Encoding.UTF8.GetBytes(body), File.ReadAllBytes(path));
    }

    [Fact]
    public void EveryLanguage_HasAStrategyThatExists()
    {
        var names = typeof(BaseStrategy).Assembly.GetTypes().Where(t => typeof(IProgrammerMode).IsAssignableFrom(t) && !t.IsAbstract).Select(t => t.Name).ToList();
        foreach (string language in new[] { "Lua", "JavaScript", "C#", "CSharp", "Python" })
            Assert.Contains(DownloadedScripts.StrategyFor(language), names);
        Assert.Null(DownloadedScripts.StrategyFor("Cobol"));
        Assert.Throws<NotSupportedException>(() => Open().Save(Script(language: "Cobol")));
    }

    [Fact]
    public void Save_NeverReplacesAFile()
    {
        Directory.CreateDirectory(Path.Combine(folder, "Scripts"));
        string own = Path.Combine(folder, "Scripts", "Careful martingale.lua");
        File.WriteAllText(own, "my own");
        string path = Open().Save(Script());
        Assert.EndsWith("Careful martingale (2).lua", path);
        Assert.Equal("my own", File.ReadAllText(own));
        Assert.Null(Open().Identify(own));
    }

    [Fact]
    public void Save_UsesAnUnchangedFileAgain_ButNotOneTheUserChanged()
    {
        DownloadedScripts scripts = Open();
        LibraryScript script = Script();
        string first = scripts.Save(script);
        Assert.Equal(first, scripts.Save(script));
        File.AppendAllText(first, "-- mine");
        string second = scripts.Save(script);
        Assert.NotEqual(first, second);
        Assert.EndsWith("-- mine", File.ReadAllText(first));
    }

    [Fact]
    public void Money_IsBlocked_UntilTheUserAllowsIt_AlsoAfterARestart()
    {
        string path = Open().Save(Script());
        DownloadedScript script = Open().Identify(path)!;
        Assert.False(Open().MayMoveMoney(script));
        Open().AllowMoney(path, true);
        Assert.True(Open().MayMoveMoney(script));
        Open().AllowMoney(path, false);
        Assert.False(Open().MayMoveMoney(script));
    }

    [Fact]
    public void AChangedScript_AndCopies_StayMarked_AndAreNotAllowed()
    {
        DownloadedScripts scripts = Open();
        string path = scripts.Save(Script());
        scripts.AllowMoney(path, true);
        File.AppendAllText(path, "-- changed");
        DownloadedScript changed = scripts.Identify(path)!;
        Assert.True(changed.AllowMoney);

        string savedAs = Path.Combine(folder, "other.lua");
        File.Copy(path, savedAs);
        scripts.Copied(changed, savedAs);
        Assert.False(scripts.Identify(savedAs)!.AllowMoney);
        Assert.True(scripts.Identify(path)!.AllowMoney);
    }

    [Fact]
    public void AnUnchangedCopyMadeOutsideTheBot_IsRecognised()
    {
        DownloadedScripts scripts = Open();
        string path = scripts.Save(Script());
        scripts.AllowMoney(path, true);
        string copy = Path.Combine(folder, "copy.lua");
        File.Copy(path, copy);
        Assert.False(scripts.MayMoveMoney(scripts.Identify(copy)!));
        File.AppendAllText(copy, "-- changed later");
        Assert.NotNull(scripts.Identify(copy));
    }

    [Fact]
    public void OwnScripts_AreNotMarked()
    {
        DownloadedScripts scripts = Open();
        string path = scripts.Save(Script());
        string own = Path.Combine(folder, "own.lua");
        File.WriteAllText(own, "print(1)");
        Assert.Null(scripts.Identify(own));
        Assert.Null(scripts.Identify(null));
        Assert.Null(scripts.Identify(Path.Combine(folder, "missing.lua")));
        File.WriteAllText(path, "a new script of the user");
        scripts.Forget(path);
        Assert.Null(scripts.Identify(path));
    }

    [Fact]
    public void ADamagedList_IsNotTakenForAnEmptyOne()
    {
        DownloadedScripts scripts = Open();
        string path = scripts.Save(Script());
        DownloadedScript script = scripts.Identify(path)!;
        File.WriteAllText(ListFile, "{ damaged");
        Assert.Throws<IOException>(() => scripts.Identify(path));
        Assert.Throws<IOException>(() => scripts.MayMoveMoney(script));
        Assert.Throws<IOException>(() => scripts.Save(Script("other", "Other")));
        Assert.Single(Directory.GetFiles(Path.Combine(folder, "Scripts")));
    }

    [Theory]
    [InlineData("../../evil", "evil")]
    [InlineData("C:\\Windows\\x.exe", "C Windows x exe")]
    [InlineData("CON", "CON_")]
    [InlineData("...", "Script")]
    [InlineData("", "Script")]
    [InlineData(null, "Script")]
    [InlineData("a:b*c?", "a b c")]
    [InlineData("Größe 日本", "Größe 日本")]
    public void FileNames_AreSafe(string? name, string expected) => Assert.Equal(expected, DownloadedScripts.FileName(name));

    [Fact]
    public void LongNames_AreCut() => Assert.InRange(DownloadedScripts.FileName(new string('a', 500)).Length, 1, 80);
}
