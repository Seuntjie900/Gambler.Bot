using Avalonia.Controls;
using Gambler.Bot.ViewModels.Common;
using System;

namespace Gambler.Bot.Views.Common
{
    /// <summary>Downloads the update when it opens. The user can't close it: it closes when the download ends.</summary>
    public partial class UpdateProgressWindow : Window
    {
        private bool canClose;

        public UpdateProgressWindow()
        {
            InitializeComponent();
        }

        protected override async void OnOpened(EventArgs e)
        {
            base.OnOpened(e);
            if (DataContext is UpdateProgressViewModel viewModel)
                await viewModel.DownloadAsync();
            if (canClose)
                return;
            canClose = true;
            Close();
        }

        protected override void OnClosing(WindowClosingEventArgs e)
        {
            if (e.CloseReason is WindowCloseReason.OSShutdown or WindowCloseReason.ApplicationShutdown)
                canClose = true;
            e.Cancel = !canClose;
            base.OnClosing(e);
        }
    }
}
