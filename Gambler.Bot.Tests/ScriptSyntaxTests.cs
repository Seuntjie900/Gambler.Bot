using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.ScriptEditing;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using System.Text.RegularExpressions;

namespace Gambler.Bot.Tests;

public class ScriptSyntaxTests
{
    [Theory]
    [InlineData(ScriptLanguage.Lua, "LUATemplate.lua")]
    [InlineData(ScriptLanguage.JavaScript, "JSTemplate.js")]
    [InlineData(ScriptLanguage.Python, "PYTemplate.py")]
    [InlineData(ScriptLanguage.CSharp, "CSTemplate.cs")]
    public void TheDefaultScripts_AreFine(ScriptLanguage language, string template)
    {
        using var stream = typeof(BaseStrategy).Assembly.GetManifestResourceStream("Gambler.Bot.Strategies.Samples." + template)!;

        Assert.Null(ScriptSyntax.Check(new StreamReader(stream).ReadToEnd(), language));
    }

    [Theory]
    [InlineData(ScriptLanguage.Lua, "lua")]
    [InlineData(ScriptLanguage.JavaScript, "js")]
    [InlineData(ScriptLanguage.Python, "python")]
    [InlineData(ScriptLanguage.CSharp, "csharp")]
    public void TheExamplesInTheGuide_AreFine(ScriptLanguage language, string fence)
    {
        string guide = File.ReadAllText(Path.Combine(RepoRoot(), "ProgrammerMode.md")).ReplaceLineEndings("\n");
        var examples = Regex.Matches(guide, $"^```{fence}\n(.*?)^```", RegexOptions.Multiline | RegexOptions.Singleline).Select(m => m.Groups[1].Value).ToList();

        Assert.NotEmpty(examples);
        Assert.All(examples, e => Assert.Null(ScriptSyntax.Check(e, language)));
    }

    [Theory]
    [InlineData(ScriptLanguage.Lua, "x = 1\nif x then\n  x = = 2\nend", 3)]
    [InlineData(ScriptLanguage.Lua, "function Reset()\n  x = 1\n", 3)]
    [InlineData(ScriptLanguage.JavaScript, "var x = 1;\nif (x) {\n  x = = 2;\n}", 3)]
    [InlineData(ScriptLanguage.JavaScript, "function Reset() {\n  x = 1;\n", 3)]
    [InlineData(ScriptLanguage.Python, "x = 1\nif x:\n    x = = 2\n", 3)]
    [InlineData(ScriptLanguage.Python, "def Reset():\nx = 1\n", 2)]
    [InlineData(ScriptLanguage.CSharp, "decimal x = 1;\nif (x > 0) {\n  x = = 2;\n}", 3)]
    [InlineData(ScriptLanguage.CSharp, "void Reset()\n{\n  var x = 1\n}", 3)]
    public void AMistake_IsFoundOnItsLine(ScriptLanguage language, string script, int line)
    {
        var problem = ScriptSyntax.Check(script, language);

        Assert.NotNull(problem);
        Assert.Equal(line, problem.Line);
        Assert.False(string.IsNullOrWhiteSpace(problem.Message));
        Assert.DoesNotContain("script:", problem.Message);
        Assert.Equal(problem, ScriptSyntax.Check(script.Replace("\n", "\r\n"), language));
    }

    [Theory]
    [InlineData(ScriptLanguage.JavaScript, "var x = 1;\n  x = = 2;", 7)]
    [InlineData(ScriptLanguage.Python, "x = 1\nx = = 2\n", 5)]
    [InlineData(ScriptLanguage.CSharp, "var x = 1;\n  x = = 2;", 7)]
    public void TheColumn_IsGivenWhereTheParserKnowsIt(ScriptLanguage language, string script, int column)
    {
        Assert.Equal(column, ScriptSyntax.Check(script, language)!.Column);
    }

    [Theory]
    [InlineData(ScriptLanguage.Lua)]
    [InlineData(ScriptLanguage.JavaScript)]
    [InlineData(ScriptLanguage.Python)]
    [InlineData(ScriptLanguage.CSharp)]
    public void Checking_DoesNotRunTheScript(ScriptLanguage language)
    {
        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string path = file.Replace('\\', '/');
        // each would never end, throw, or leave a file behind if it ran
        string script = language switch
        {
            ScriptLanguage.Lua => $"io.open('{path}', 'w'):close()\nerror('ran')\nwhile true do end",
            ScriptLanguage.JavaScript => "nothing.called.this();\nwhile (true) { }",
            ScriptLanguage.Python => $"open('{path}', 'w').close()\nraise Exception('ran')\nwhile True:\n    pass\n",
            _ => $"System.IO.File.WriteAllText(\"{path}\", \"\");\nthrow new System.Exception();",
        };

        Assert.Null(ScriptSyntax.Check(script, language));
        Assert.False(File.Exists(file));
    }

    [Theory]
    [InlineData(ScriptLanguage.Lua, "")]
    [InlineData(ScriptLanguage.JavaScript, "")]
    [InlineData(ScriptLanguage.Python, "")]
    [InlineData(ScriptLanguage.CSharp, "")]
    [InlineData(ScriptLanguage.Lua, "#!/usr/bin/lua\nx = 'héé'")]
    [InlineData(ScriptLanguage.Python, "# -*- coding: utf-8 -*-\nx = 'héé'")]
    [InlineData(ScriptLanguage.CSharp, "using System.Linq;\nint x = 1;\nx++;")]
    public void OtherValidScripts_AreFine(ScriptLanguage language, string script)
    {
        Assert.Null(ScriptSyntax.Check(script, language));
    }

    /// <summary>The check must not complain about what the bot would run, or miss what it would not.</summary>
    [Theory]
    [InlineData(ScriptLanguage.Lua, "return 1")]
    [InlineData(ScriptLanguage.Lua, "goto nowhere")]
    [InlineData(ScriptLanguage.Lua, "break")]
    [InlineData(ScriptLanguage.JavaScript, "return 1;")]
    [InlineData(ScriptLanguage.JavaScript, "let a = 1; let a = 2;")]
    [InlineData(ScriptLanguage.JavaScript, "var a = 010; with ({}) { }")]
    [InlineData(ScriptLanguage.JavaScript, "var a = /(/;")]
    [InlineData(ScriptLanguage.JavaScript, "await 1;")]
    [InlineData(ScriptLanguage.Python, "return 1")]
    [InlineData(ScriptLanguage.Python, "print 'x'")]
    [InlineData(ScriptLanguage.Python, "break")]
    [InlineData(ScriptLanguage.CSharp, "return 1;")]
    [InlineData(ScriptLanguage.CSharp, "int a = 1\nint b = 2;")]
    [InlineData(ScriptLanguage.CSharp, "await System.Threading.Tasks.Task.CompletedTask;")]
    public void TheCheckAgreesWithTheBot(ScriptLanguage language, string script)
    {
        Assert.Equal(Loads(language, script), ScriptSyntax.Check(script, language) == null);
    }

    static bool Loads(ScriptLanguage language, string script)
    {
        BaseStrategy strategy = language switch
        {
            ScriptLanguage.Lua => new ProgrammerLUA(),
            ScriptLanguage.JavaScript => new ProgrammerJS(),
            ScriptLanguage.Python => new ProgrammerPython(),
            _ => new ProgrammerCS(),
        };
        var stats = new SessionStats();
        strategy.OnNeedStats += (_, _) => stats;
        strategy.NeedBalance += () => 1m;
        bool failed = false;
        var programmer = (IProgrammerMode)strategy;
        programmer.OnScriptError += (_, _) => failed = true;
        string file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, script);
            programmer.FileName = file;
            programmer.CreateRuntime();
            programmer.LoadScript();
            return !failed;
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            File.Delete(file);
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
