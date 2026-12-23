using System;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ReactiveUI.Avalonia;
using Gambler.Bot.Classes;
using Gambler.Bot.ViewModels.Common;
using ReactiveUI;
using System.Threading.Tasks;

namespace Gambler.Bot.Views.Common
{
    public partial class RollVerifierView : ReactiveUserControl<RollVerifierViewModel>
    {
        public RollVerifierView()
        {
            InitializeComponent();
            this.WhenActivated((Action<IDisposable> d) =>
            {
                ViewModel.SaveFileInteraction.RegisterHandler(SaveFile);
            });
        }
        async Task SaveFile(IInteractionContext<FilePickerSaveOptions, string?> interaction)
        {
            await IOHelper.SaveFile(interaction, TopLevel.GetTopLevel(this));
        }
    }
}
