using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Gambler.Bot.Classes;
using Gambler.Bot.ViewModels.Common;
using ReactiveUI;
using ReactiveUI.Avalonia;
using System;
using System.Threading.Tasks;

namespace Gambler.Bot.Views.Common
{
    public partial class SimulationView : ReactiveUserControl<SimulationViewModel>
    {
        public SimulationView()
        {
            InitializeComponent();
            this.WhenActivated((Action<IDisposable> d) =>
            {
                if (ViewModel != null)
                    d(ViewModel.SaveFileInteraction.RegisterHandler(SaveFile));
            });
        }

        async Task SaveFile(IInteractionContext<FilePickerSaveOptions, string?> interaction)
            => await IOHelper.SaveFile(interaction, TopLevel.GetTopLevel(this));
    }
}
