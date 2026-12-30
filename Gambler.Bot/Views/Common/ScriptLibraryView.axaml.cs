using Avalonia.Controls;
using Avalonia.Interactivity;
using Gambler.Bot.ScriptLibrary;
using Gambler.Bot.ViewModels.Common;
using System;

namespace Gambler.Bot.Views.Common
{
    public partial class ScriptLibraryView : UserControl
    {
        public ScriptLibraryView()
        {
            InitializeComponent();
        }

        async void Website_Click(object? sender, RoutedEventArgs e)
        {
            Uri? page = ScriptLibraryClient.WebsitePage((DataContext as ScriptLibraryViewModel)?.Script?.Url);
            if (page != null && TopLevel.GetTopLevel(this) is TopLevel window)
                await window.Launcher.LaunchUriAsync(page);
        }
    }
}
