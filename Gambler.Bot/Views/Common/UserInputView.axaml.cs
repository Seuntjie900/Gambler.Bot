using System;
using Avalonia.Controls;
using ReactiveUI.Avalonia;
using Avalonia.VisualTree;
using Gambler.Bot.ViewModels.Common;
using ReactiveUI;
using System.Reactive;
using System.Threading.Tasks;
using WebSocket4Net.Command;

namespace Gambler.Bot.Views.Common
{
    public partial class UserInputView : ReactiveUserControl<UserInputViewModel>
    {
        public UserInputView()
        {
            InitializeComponent();
            if (!Design.IsDesignMode)
            {
                this.WhenActivated((Action<IDisposable> action) =>
                {
                    ViewModel!.CloseDialogInteraction.RegisterHandler(CloseDialog);
                });
            }
        }

        private async Task CloseDialog(IInteractionContext<Unit?, Unit?> context)
        {
            var ParentWindow = this.FindAncestorOfType<Window>();
            context.SetOutput(null);
            ParentWindow.Close();
        }
    }
}
