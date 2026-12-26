using System;
using Avalonia.Controls;
using ReactiveUI.Avalonia;
using Avalonia.VisualTree;
using Gambler.Bot.ViewModels.AppSettings;
using Gambler.Bot.ViewModels.Common;
using Gambler.Bot.Views.Common;
using ReactiveUI;
using System.Reactive;
using System.Threading.Tasks;

namespace Gambler.Bot.Views.AppSettings
{
    public partial class GlobalSettingsView :  ReactiveUserControl<GlobalSettingsViewModel>
    {
        public GlobalSettingsView()
        {
            InitializeComponent();
            if (!Design.IsDesignMode)
            {
                this.WhenActivated((Action<IDisposable> action) =>
                {
                    ViewModel!.CloseWindow.RegisterHandler(DoCloseWindow);
                    

                });
            }
        }
        private async Task DoCloseWindow(IInteractionContext<Unit?,Unit?> interaction)
        {
            var ParentWindow = this.FindAncestorOfType<Window>();
            interaction.SetOutput(null);
            ParentWindow.Close();
        }
    }
}
