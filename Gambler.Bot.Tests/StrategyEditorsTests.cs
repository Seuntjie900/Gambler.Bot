using Gambler.Bot.Classes.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using System.Text.RegularExpressions;

namespace Gambler.Bot.Tests;

public class StrategyEditorsTests
{
    class StrategyA { }
    class StrategyB : StrategyA { }
    class StrategyC { }

    [EditsStrategy(typeof(StrategyA))]
    class EditorA
    {
        public EditorA(string name) => Name = name;
        public string Name { get; }
    }

    [EditsStrategy(typeof(StrategyC))]
    class EditorC { }

    [EditsStrategy(typeof(StrategyA))]
    class AnotherEditorA { }

    [EditsStrategy(typeof(StrategyC))]
    abstract class AbstractEditor { }

    class NotAnEditor { }

    static StrategyEditors Editors() => StrategyEditors.Discover(new[] { typeof(EditorA), typeof(EditorC), typeof(NotAnEditor) });

    [Fact]
    public void Discover_FindsTheMarkedViewModels()
    {
        var editors = Editors();

        Assert.Equal(2, editors.All.Count);
        Assert.Equal(typeof(EditorA), editors.EditorFor(typeof(StrategyA)));
        Assert.Equal(typeof(EditorC), editors.EditorFor(typeof(StrategyC)));
    }

    [Fact]
    public void ASubclass_UsesItsBaseStrategysEditor()
    {
        Assert.Equal(typeof(EditorA), Editors().EditorFor(typeof(StrategyB)));
    }

    [Fact]
    public void AStrategyWithoutAnEditor_GetsNone()
    {
        Assert.Null(Editors().EditorFor(typeof(NotAnEditor)));
        Assert.Null(Editors().Create(typeof(NotAnEditor)));
    }

    [Fact]
    public void Create_PassesTheArguments()
    {
        var editor = Assert.IsType<EditorA>(Editors().Create(typeof(StrategyB), "logger"));

        Assert.Equal("logger", editor.Name);
    }

    [Fact]
    public void TwoEditorsForOneStrategy_AreRefused()
    {
        var e = Assert.Throws<InvalidOperationException>(() => StrategyEditors.Discover(new[] { typeof(EditorA), typeof(AnotherEditorA) }));

        Assert.Contains(nameof(StrategyA), e.Message);
    }

    [Fact]
    public void AnAbstractEditor_IsRefused()
    {
        Assert.Throws<InvalidOperationException>(() => StrategyEditors.Discover(new[] { typeof(AbstractEditor) }));
    }

    [Fact]
    public void Missing_ListsStrategiesWithoutAnEditor()
    {
        Assert.Equal(new[] { typeof(NotAnEditor) }, Editors().Missing(new[] { typeof(StrategyB), typeof(NotAnEditor) }));
    }

    /// <summary>
    /// The app is not referenced here (it would pull in Avalonia), so this reads the view model
    /// sources: every strategy the bot offers must have one view model marked for it.
    /// </summary>
    [Fact]
    public void EveryStrategy_HasAViewModelMarkedForIt()
    {
        var strategies = typeof(BaseStrategy).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(BaseStrategy).IsAssignableFrom(t))
            .Select(t => t.Name)
            .ToList();
        string viewModels = Path.Combine(RepoRoot(), "Gambler.Bot", "ViewModels");
        var marked = Directory.EnumerateFiles(viewModels, "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"\[EditsStrategy\(typeof\((?:[\w.]+\.)?(\w+)\)\)\]").Select(m => m.Groups[1].Value))
            .ToList();

        Assert.NotEmpty(strategies);
        Assert.Empty(strategies.Except(marked));
        Assert.Equal(marked.Count, marked.Distinct().Count());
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
