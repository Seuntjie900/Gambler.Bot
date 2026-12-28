using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.RangeDice;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.ScriptEditing;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using System.Text.RegularExpressions;

namespace Gambler.Bot.Tests;

/// <summary>The names the script editor offers are the ones scripts really get, and the ones the guide describes.</summary>
public class ScriptCatalogTests
{
    // given to scripts, but left out of the guide and so of the editor
    static readonly string[] NotOffered = ["ResetBuiltIn", "resetbuiltin", "Game", "ErrorArgs"];

    [Fact]
    public void TheDescribedMembers_AreThoseOfTheRealTypes()
    {
        Assert.Empty(ScriptCatalog.Drift());
    }

    [Theory]
    [InlineData(ScriptLanguage.Lua)]
    [InlineData(ScriptLanguage.JavaScript)]
    [InlineData(ScriptLanguage.Python)]
    [InlineData(ScriptLanguage.CSharp)]
    public void TheVariablesAndFunctions_AreThoseTheScriptGets(ScriptLanguage language)
    {
        var given = language == ScriptLanguage.CSharp
            ? typeof(Globals).GetProperties().Select(p => p.Name)
            : NamesInRunningScript(language);
        var offered = ScriptCatalog.Globals(language).Where(e => e.Kind != ScriptEntryKind.Callback).Select(e => e.Name);

        Assert.Equal(given.Except(NotOffered).Order(StringComparer.Ordinal), offered.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Functions_TakeTheParametersTheyAreListedWith()
    {
        foreach (var function in ScriptCatalog.Globals(ScriptLanguage.CSharp).Where(e => e.Kind == ScriptEntryKind.Function))
        {
            Type type = typeof(Globals).GetProperty(function.Name)!.PropertyType;
            Assert.True(typeof(Delegate).IsAssignableFrom(type), function.Name);
            Assert.True(type.GetMethod("Invoke")!.GetParameters().Length == function.Parameters.Count, function.Name);
        }
    }

    [Fact]
    public void LegacyFunctions_TakeTheSameParametersAsTheirReplacement()
    {
        var all = ScriptCatalog.Globals(ScriptLanguage.Lua);
        foreach (var function in all.Where(e => e.IsLegacy && e.Kind == ScriptEntryKind.Function))
        {
            var replacement = all.FirstOrDefault(e => !e.IsLegacy && e.Description != function.Description && function.Description == $"The same as {e.Name}.");
            if (replacement != null)
                Assert.Equal(replacement.Parameters, function.Parameters);
        }
    }

    [Fact]
    public void ObjectsHaveTheMembersOfTheirVariablesType()
    {
        var types = new Dictionary<string, Type> { ["Stats"] = typeof(SessionStats), ["SiteStats"] = typeof(SiteStats), ["SiteDetails"] = typeof(SiteDetails) };
        foreach (var (name, type) in types)
        {
            var entry = ScriptCatalog.Globals(ScriptLanguage.CSharp).Single(e => e.Name == name);
            Assert.Equal(type, typeof(Globals).GetProperty(name)!.PropertyType);
            Assert.All(ScriptCatalog.Members(entry.Object!.Value), m => Assert.NotNull(type.GetProperty(m.Name)));
        }
    }

    [Fact]
    public void EveryNameAndSection_IsInTheGuide()
    {
        string guide = File.ReadAllText(Path.Combine(RepoRoot(), "ProgrammerMode.md"));
        var sections = Regex.Matches(guide, @"^#+ (.+?)\s*$", RegexOptions.Multiline)
            .Select(m => Regex.Replace(m.Groups[1].Value.ToLowerInvariant(), @"[^\w\- ]", "").Replace(' ', '-'))
            .ToHashSet();
        var words = Regex.Matches(guide, @"\w+").Select(m => m.Value).ToHashSet();
        var entries = ScriptCatalog.Globals(ScriptLanguage.Lua)
            .Concat(Enum.GetValues<ScriptObject>().SelectMany(ScriptCatalog.Members))
            .ToList();

        Assert.Empty(entries.Select(e => e.Name).Where(n => !words.Contains(n)));
        Assert.Empty(entries.Select(e => e.Section).Distinct().Where(s => !sections.Contains(s)));
    }

    [Fact]
    public void EveryPropertyInTheGuidesClassReference_IsOffered()
    {
        string guide = File.ReadAllText(Path.Combine(RepoRoot(), "ProgrammerMode.md"));
        var sections = new Dictionary<string, ScriptObject>
        {
            ["SessionStats"] = ScriptObject.Stats,
            ["SiteStats"] = ScriptObject.SiteStats,
            ["SiteDetails"] = ScriptObject.SiteDetails,
        };
        foreach (var (heading, scriptObject) in sections)
        {
            string section = Regex.Match(guide, $@"^### {heading}\s*$(.*?)(?=^### )", RegexOptions.Multiline | RegexOptions.Singleline).Groups[1].Value;
            var documented = Regex.Matches(section, @"^\| (`[^|]+) \|", RegexOptions.Multiline)
                .SelectMany(row => Regex.Matches(row.Groups[1].Value, @"`(\w+)`"))
                .Select(m => m.Groups[1].Value)
                .ToList();

            Assert.NotEmpty(documented);
            Assert.Empty(documented.Except(ScriptCatalog.Members(scriptObject).Select(m => m.Name)));
        }
    }

    [Theory]
    [InlineData(ScriptObject.NextBet, "Amount", "Amount: decimal", "")]
    [InlineData(ScriptObject.NextBet, "Chance", "Chance: decimal", "Dice,Twist,HiLo")]
    [InlineData(ScriptObject.PreviousBet, "Crash", "Crash: decimal", "Crash")]
    [InlineData(ScriptObject.PreviousBet, "Result", "Result: decimal or int", "Limbo,HiLo")]
    [InlineData(ScriptObject.Stats, "OppositeWins", "OppositeWins: long?", "")]
    [InlineData(ScriptObject.SiteDetails, "Currencies", "Currencies: list of string", "")]
    public void Members_ShowTheirTypeAndGames(ScriptObject scriptObject, string name, string signature, string games)
    {
        var member = ScriptCatalog.Members(scriptObject).Single(m => m.Name == name);

        Assert.Equal(signature, member.Signature);
        Assert.Equal(games, string.Join(",", member.Games));
    }

    /// <summary>Everything global while CalculateBet runs, less what the language itself has.</summary>
    static List<string> NamesInRunningScript(ScriptLanguage language)
    {
        // the names go through Print, one at a time
        var (extension, script) = language switch
        {
            ScriptLanguage.Lua => ("lua", "function Reset() end\nfunction CalculateBet() for name in pairs(_G) do Print(name) end end"),
            ScriptLanguage.JavaScript => ("js", "function Reset() {}\nfunction CalculateBet() { for (const name of Object.getOwnPropertyNames(globalThis)) Print(name); }"),
            _ => ("py", "def Reset():\n    pass\ndef CalculateBet():\n    for name in list(globals().keys()):\n        Print(name)\n"),
        };
        BaseStrategy strategy = language switch
        {
            ScriptLanguage.Lua => new ProgrammerLUA(),
            ScriptLanguage.JavaScript => new ProgrammerJS(),
            _ => new ProgrammerPython(),
        };
        var stats = new SessionStats();
        var names = new List<string>();
        var errors = new List<string>();
        var programmer = (IProgrammerMode)strategy;
        programmer.OnPrint += (_, e) => names.Add(e.Message);
        programmer.OnScriptError += (_, e) => errors.Add(e.Message);
        strategy.OnNeedStats += (_, _) => stats;
        strategy.NeedBalance += () => 1m;

        string file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.{extension}");
        try
        {
            File.WriteAllText(file, script);
            programmer.FileName = file;
            programmer.CreateRuntime();
            programmer.LoadScript();
            programmer.SetSimulation(true);
            programmer.UpdateSessionStats(stats);
            programmer.UpdateSiteStats(new SiteStats());
            programmer.UpdateSite(new SiteDetails { name = "site", Currencies = ["btc"], GameSettings = new() }, "btc");
            strategy.RunReset(Games.RangeDice);
            // range dice, because it sets the most variables for version 3 scripts
            strategy.CalculateNextBet(new RangeDiceBet { TotalAmount = 1 }, true);
        }
        finally
        {
            File.Delete(file);
        }

        Assert.Empty(errors);
        Assert.Contains("CalculateBet", names);
        return names.Except(["Reset", "CalculateBet"]).Except(OwnNames(language)).ToList();
    }

    static IEnumerable<string> OwnNames(ScriptLanguage language)
    {
        switch (language)
        {
            case ScriptLanguage.Lua:
                using (var lua = new NLua.Lua())
                    // print is Lua's own, but the bot replaces it
                    return lua.GetTable("_G").Keys.Cast<object>().Select(k => k.ToString()!).Except(["print"]).ToList();
            case ScriptLanguage.JavaScript:
                return new Jint.Engine().Evaluate("Object.getOwnPropertyNames(globalThis).join()").ToString().Split(',');
            default:
                return ["__builtins__", "__name__", "__file__", "__doc__", "__package__", "__loader__", "__spec__"];
        }
    }

    static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Gambler.Bot.sln")))
                return dir.FullName;
        }
        throw new InvalidOperationException("Could not find the repository root.");
    }
}
