using Gambler.Bot.Strategies.ScriptEditing;

namespace Gambler.Bot.Tests;

/// <summary>Completion and help in the script editor. The caret is written as ^.</summary>
public class ScriptAssistantTests
{
    static ScriptCompletion? Complete(ScriptLanguage language, string script, bool asked = false)
        => ScriptAssistant.Complete(script.Remove(script.IndexOf('^'), 1), script.IndexOf('^'), language, asked);

    static string[] Names(ScriptLanguage language, string script, bool asked = false)
        => Complete(language, script, asked)?.Entries.Select(e => e.Name).ToArray() ?? [];

    static string? Help(ScriptLanguage language, string script)
        => ScriptAssistant.Help(script.Remove(script.IndexOf('^'), 1), script.IndexOf('^'), language)?.Signature;

    public static TheoryData<ScriptLanguage> Languages => new(Enum.GetValues<ScriptLanguage>());

    [Theory, MemberData(nameof(Languages))]
    public void TypingAName_OffersTheVariablesAndFunctions(ScriptLanguage language)
    {
        Assert.Contains("NextBet", Names(language, "N^"));
        Assert.Equal(["Withdraw", "Win"], Names(language, "x = W^").Order().Reverse().Where(n => char.IsUpper(n[0])));
        Assert.Contains("Print", Names(language, "pri^"));
    }

    [Theory, MemberData(nameof(Languages))]
    public void ADot_OffersTheMembers(ScriptLanguage language)
    {
        Assert.Contains("Profit", Names(language, "x = Stats.^"));
        Assert.Contains("Wagered", Names(language, "SiteStats.W^"));
        Assert.Contains("Currencies", Names(language, "SiteDetails.^"));
        Assert.Contains("Chance", Names(language, "NextBet.^"));
        Assert.Contains("TotalAmount", Names(language, "NextBet.Amount = PreviousBet.^"));
        Assert.DoesNotContain("TotalAmount", Names(language, "NextBet.^"));
        Assert.DoesNotContain("Print", Names(language, "Stats.^"));
    }

    [Theory, MemberData(nameof(Languages))]
    public void OtherObjects_OfferNothing(ScriptLanguage language)
    {
        Assert.Empty(Names(language, "mine.^"));
        Assert.Empty(Names(language, "Stats.Profit.^"));
        Assert.Empty(Names(language, "SiteDetails.GameSettings.^"));
        Assert.Empty(Names(language, "x = 1.^"));
        Assert.Empty(Names(language, "x = 1e^"));
    }

    [Theory, MemberData(nameof(Languages))]
    public void TheSettingsOfAGame_AreOffered(ScriptLanguage language)
    {
        Assert.Contains("MaxRoll", Names(language, "SiteDetails.GameSettings[\"Dice\"].^"));
    }

    [Theory]
    [InlineData(ScriptLanguage.Lua, "function OnError(e)\n  e.^\nend")]
    [InlineData(ScriptLanguage.JavaScript, "function OnError(e) {\n  e.^\n}")]
    [InlineData(ScriptLanguage.Python, "def OnError(e):\n    e.^")]
    [InlineData(ScriptLanguage.CSharp, "void OnError(dynamic e)\n{\n  e.^\n}")]
    public void TheParameterOfOnError_OffersItsMembers(ScriptLanguage language, string script)
    {
        Assert.Equal(["Action", "Handled", "Message", "Type"], Names(language, script));
    }

    [Theory]
    [InlineData(ScriptLanguage.Lua, "-- S^")]
    [InlineData(ScriptLanguage.Lua, "--[[ a\nS^")]
    [InlineData(ScriptLanguage.Lua, "x = [==[ ]] S^")]
    [InlineData(ScriptLanguage.Lua, "x = 'it\\'s S^")]
    [InlineData(ScriptLanguage.JavaScript, "// S^")]
    [InlineData(ScriptLanguage.JavaScript, "/* a\nS^")]
    [InlineData(ScriptLanguage.JavaScript, "x = `a\nS^")]
    [InlineData(ScriptLanguage.Python, "# S^")]
    [InlineData(ScriptLanguage.Python, "\"\"\" a\n' S^")]
    [InlineData(ScriptLanguage.Python, "f\"{Win} S^")]
    [InlineData(ScriptLanguage.CSharp, "// S^")]
    [InlineData(ScriptLanguage.CSharp, "x = @\"c:\\\"\"S^")]
    [InlineData(ScriptLanguage.CSharp, "$\"{{S^")]
    [InlineData(ScriptLanguage.CSharp, "\"\"\"\n \" S^")]
    public void StringsAndComments_OfferNothing(ScriptLanguage language, string script)
    {
        Assert.Empty(Names(language, script, asked: true));
    }

    [Theory]
    [InlineData(ScriptLanguage.Lua, "-- it's\nS^")]
    [InlineData(ScriptLanguage.Lua, "--[[ a ]] S^")]
    [InlineData(ScriptLanguage.Lua, "x = \"a\" .. S^")]
    [InlineData(ScriptLanguage.Lua, "x = \"a\"..S^")]
    [InlineData(ScriptLanguage.Lua, "x = t[1] S^")]
    [InlineData(ScriptLanguage.JavaScript, "x = `${S^")]
    [InlineData(ScriptLanguage.JavaScript, "x = `${ {a: 1}.a } b` + S^")]
    [InlineData(ScriptLanguage.JavaScript, "x = 'not closed\nS^")]
    [InlineData(ScriptLanguage.Python, "f'{S^")]
    [InlineData(ScriptLanguage.Python, "''' ' ''' + S^")]
    [InlineData(ScriptLanguage.CSharp, "Print($\"{S^")]
    [InlineData(ScriptLanguage.CSharp, "Print($\"{x} b\" + S^")]
    [InlineData(ScriptLanguage.CSharp, "x = @\"c:\\\" + S^")]
    public void CodeNextToStringsAndComments_IsCode(ScriptLanguage language, string script)
    {
        Assert.Contains("Stats", Names(language, script));
    }

    [Theory]
    [InlineData(ScriptLanguage.Lua, "while x do^")] // or Enter would turn it into dobet
    [InlineData(ScriptLanguage.JavaScript, "return^")]
    [InlineData(ScriptLanguage.Python, "x = not^")]
    [InlineData(ScriptLanguage.Lua, "local pr^")]
    [InlineData(ScriptLanguage.JavaScript, "let b^")]
    [InlineData(ScriptLanguage.CSharp, "decimal b^")]
    [InlineData(ScriptLanguage.Lua, "^")]
    [InlineData(ScriptLanguage.Lua, "x = profits^")]
    public void Typing_IsNotInterrupted(ScriptLanguage language, string script)
    {
        Assert.Empty(Names(language, script));
    }

    [Theory, MemberData(nameof(Languages))]
    public void Asking_OffersEverythingAndMatchesInsideNames(ScriptLanguage language)
    {
        Assert.Equal(ScriptCatalog.Globals(language).Count, Names(language, "^", asked: true).Length);
        Assert.Contains("MaxProfit", Names(language, "Stats.profit^", asked: true));
        Assert.Equal("Profit", Names(language, "Stats.profit^", asked: true)[0]);
    }

    [Theory]
    [InlineData(ScriptLanguage.Lua, "function ^", "CalculateBet,OnError,Reset,dobet")]
    [InlineData(ScriptLanguage.JavaScript, "function ^", "CalculateBet,OnError,Reset")]
    [InlineData(ScriptLanguage.Python, "def ^", "CalculateBet,OnError,Reset")]
    [InlineData(ScriptLanguage.CSharp, "void ^", "CalculateBet,OnError,Reset")]
    public void NamingAFunction_OffersTheOnesTheBotCalls(ScriptLanguage language, string script, string expected)
    {
        Assert.Equal(expected.Split(','), Names(language, script, asked: true));
    }

    [Fact]
    public void Version3Names_AreOnlyForLua_AndComeLast()
    {
        Assert.Equal(["Profit"], Names(ScriptLanguage.Lua, "Stats.Profit^")[..1]);
        Assert.Contains("previousbet", Names(ScriptLanguage.Lua, "prev^"));
        Assert.Equal(["PreviousBet"], Names(ScriptLanguage.JavaScript, "prev^"));
        Assert.Equal(["Stop", "stop"], Names(ScriptLanguage.Lua, "Sto^"));
        Assert.Contains("TotalAmount", Names(ScriptLanguage.Lua, "lastBet.^"));
        Assert.Contains("edge", Names(ScriptLanguage.Lua, "site.^"));
    }

    [Fact]
    public void InTheMiddleOfAWord_TheWholeWordIsReplaced()
    {
        var completion = Complete(ScriptLanguage.Lua, "x = Sta^ts.Profit", asked: true)!;

        Assert.Equal((4, 9, "Sta"), (completion.Start, completion.End, completion.Word));
    }

    [Fact]
    public void AWordThatIsAlreadyWritten_IsComplete_UnlessItNeedsItsParentheses()
    {
        var profit = Complete(ScriptLanguage.Lua, "x = Stats.Profit^")!;
        var stop = Complete(ScriptLanguage.Lua, "Stop^")!;

        Assert.True(profit.IsComplete(profit.Entries[0]));
        Assert.False(profit.IsComplete(profit.Entries[1]));
        Assert.False(stop.IsComplete(stop.Entries[0]));
    }

    [Theory, MemberData(nameof(Languages))]
    public void Help_KnowsTheNameAtTheCaret(ScriptLanguage language)
    {
        Assert.Equal("Stats", Help(language, "^Stats.Profit"));
        Assert.Equal("Profit: decimal", Help(language, "Stats.Pro^fit"));
        Assert.Equal("Profit: decimal", Help(language, "Stats.Profit^ > 1"));
        Assert.Equal("Withdraw(address, amount)", Help(language, "With^draw(a, 1)"));
        Assert.Equal("Edge: decimal", Help(language, "SiteDetails.GameSettings[\"Dice\"].E^dge"));
        Assert.Null(Help(language, "min^e.Profit"));
        Assert.Null(Help(language, "mine.Pro^fit"));
        Assert.Null(Help(language, "Stats.No^pe"));
        Assert.Null(Help(language, "^"));
    }

    [Fact]
    public void Help_TellsBalancesApart()
    {
        string Section(string script) => ScriptAssistant.Help(script, script.Length, ScriptLanguage.JavaScript)!.Section;

        Assert.Equal("set-by-the-bot", Section("Balance"));
        Assert.Equal("sitestats", Section("SiteStats.Balance"));
    }

    [Theory]
    [InlineData(ScriptLanguage.Lua, "--")]
    [InlineData(ScriptLanguage.JavaScript, "//")]
    [InlineData(ScriptLanguage.Python, "#")]
    [InlineData(ScriptLanguage.CSharp, "//")]
    public void Comments_AreAddedAndRemoved(ScriptLanguage language, string mark)
    {
        const string lines = "    a\r\n\r\n        b\r\n    c";
        string commented = $"    {mark} a\r\n\r\n    {mark}     b\r\n    {mark} c";

        Assert.Equal(commented, ScriptComments.Toggle(lines, language));
        Assert.Equal(lines, ScriptComments.Toggle(commented, language));
        Assert.Equal("a", ScriptComments.Toggle(mark + "a", language));
        // a mix gets commented, so that nothing already commented comes back
        Assert.Equal($"{mark} {mark} a\n{mark} b", ScriptComments.Toggle($"{mark} a\nb", language));
        Assert.Equal(" \n", ScriptComments.Toggle(" \n", language));
    }

    [Theory]
    [InlineData("lua", ScriptLanguage.Lua)]
    [InlineData(".JS", ScriptLanguage.JavaScript)]
    [InlineData("py", ScriptLanguage.Python)]
    [InlineData("cs", ScriptLanguage.CSharp)]
    [InlineData("txt", null)]
    [InlineData(null, null)]
    public void TheLanguage_ComesFromTheExtension(string? extension, ScriptLanguage? expected)
    {
        Assert.Equal(expected, ScriptLanguages.FromExtension(extension));
    }
}
