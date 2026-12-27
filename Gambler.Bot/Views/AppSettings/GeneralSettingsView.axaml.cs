using Gambler.Bot.Classes;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Gambler.Bot.ViewModels.AppSettings;
using System.Linq;
using System.Threading.Tasks;

namespace Gambler.Bot.Views.AppSettings
{
    public partial class GeneralSettingsView : UserControl
    {
        public GeneralSettingsView()
        {
            InitializeComponent();
        }

        async void ChooseAlarm_Click(object? sender, RoutedEventArgs e)
        {
            if (await ChooseSound() is string file && DataContext is GeneralSettingsViewModel vm)
                vm.UiSettings.AlarmSound = file;
        }

        async void ChooseChime_Click(object? sender, RoutedEventArgs e)
        {
            if (await ChooseSound() is string file && DataContext is GeneralSettingsViewModel vm)
                vm.UiSettings.ChimeSound = file;
        }

        async Task<string?> ChooseSound()
        {
            var files = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                FileTypeFilter = new[] { new FilePickerFileType(Loc.Text("AppSettings.SoundFiles")) { Patterns = new[] { "*.wav", "*.mp3", "*.wma", "*.m4a", "*.ogg", "*.flac" } }, FilePickerFileTypes.All },
            });
            return files.FirstOrDefault()?.TryGetLocalPath();
        }
    }
}
