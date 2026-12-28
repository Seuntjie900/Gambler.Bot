using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Xaml.Interactivity;
using ReactiveUI.Avalonia;
using AvaloniaEdit;
using AvaloniaEdit.TextMate;
using Gambler.Bot.Behaviours;
using Gambler.Bot.Classes;
using Gambler.Bot.ViewModels.Common;
using Gambler.Bot.ViewModels.Strategies;
using ReactiveUI;
using System.Linq;
using System.Reactive;
using System.Threading.Tasks;
using System.Web;
using TextMateSharp.Grammars;

namespace Gambler.Bot.Views.Games.Strategies
{
    public partial class ProgrammerModeView : ReactiveUserControl<ProgrammerModeViewModel>
    {
        public ProgrammerModeView()
        {
            InitializeComponent();
            Editor.Options.HighlightCurrentLine = true;
            Editor.Options.AllowScrollBelowDocument = false;

            this.WhenActivated((Action<IDisposable> d) =>
            { 
                ViewModel.SaveFileInteraction.RegisterHandler(SaveFile);
                ViewModel.OpenFileInteraction.RegisterHandler(OpenFile);
            });

        }

        ScriptHelpBehavior ScriptHelp => Interaction.GetBehaviors(Editor).OfType<ScriptHelpBehavior>().First();

        void Comment_Click(object? sender, RoutedEventArgs e) => ScriptHelp.ToggleComment();

        void Help_Click(object? sender, RoutedEventArgs e) => ScriptHelp.ShowHelp();

        void Problem_Click(object? sender, RoutedEventArgs e) => ScriptHelp.GoToProblem();

        // the search panel is the editor's own, also opened with Ctrl+F
        void Find_Click(object? sender, RoutedEventArgs e) => Editor.SearchPanel?.Open();

        async Task SaveFile(IInteractionContext<FilePickerSaveOptions, string?> interaction)
        {
            await IOHelper.SaveFile(interaction, TopLevel.GetTopLevel(this));
        }

        async Task OpenFile(IInteractionContext<FilePickerOpenOptions, string?> interaction)
        {
            await IOHelper.OpenFile(interaction, TopLevel.GetTopLevel(this));
        }
    }
}
