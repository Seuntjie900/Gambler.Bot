using ActiproSoftware.UI.Avalonia.Themes;
using Gambler.Bot.Classes;
using Gambler.Bot.ViewModels.Common;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.IO;
using System.Reactive;
using System.Reactive.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace Gambler.Bot.ViewModels
{
    public class MainViewModel:ViewModelBase
    {
        private InstanceViewModel _instance;
        public InstanceViewModel Instance { get =>_instance; set { _instance = value; this.RaisePropertyChanged(); } }
        /// <summary>Shows the download of an update, and closes the app when it is ready to install.</summary>
        public Interaction<UpdateProgressViewModel, Unit?> ShowUpdateProgress { get; } = new();
        static string uiSettingsFile;
        internal static ILogger log = null;
        public MainViewModel(Microsoft.Extensions.Logging.ILogger logger) : base(logger)
        {
            _logger.LogDebug("MainViewModel created");
           
            log = logger;
            uiSettingsFile = string.Empty;
            UISettings.Portable = App.IsPortable(); //this needs to integrate with velopacks portable thing
            if (UISettings.Portable)
            {
                logger.LogDebug("Portable");
                uiSettingsFile = "";
            }
            else
            {
                uiSettingsFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Gambler.Bot");
            }
            Instance = ViewModelFactory.Current.Create<InstanceViewModel>();
            uiSettingsFile = Path.Combine(uiSettingsFile, "UISettings.json");
            if (File.Exists(uiSettingsFile))
            {
                logger.LogDebug("Loading UI settings");
                UISettings.Settings = JsonSerializer.Deserialize<UISettings>(File.ReadAllText(uiSettingsFile));
                //change the theme somehow?
                if (UISettings.Settings.DarkMode != null)
                {
                    App.Current.RequestedThemeVariant = UISettings.Settings.DarkMode == true ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
                }
                if ((UISettings.Settings?.ThemeName??"Default") != "Default")
                {
                    if (!ModernTheme.TryGetCurrent(out var theme))
                    {
                        return;
                    }
                    logger.LogDebug("Applying theme");
                    theme.Definition.AccentColorRampName = UISettings.Settings.ThemeName;
                    theme.RefreshResources();
                }
                _= Loaded();
            }
        }

        public async Task Loaded()
        {
            _logger.LogDebug("Check for updates");
            try
            {
                string mode = UISettings.Settings.UpdateMode;
                if (mode != "Auto" && mode != "Prompt")
                    return;
                AppUpdater update = await AppUpdater.CheckAsync();
                if (update == null)
                {
                    _logger.LogDebug("no updates");
                    return;
                }
                _logger.LogDebug("Updates found");
                // Yes: update now, No: update after closing, anything else: don't update
                MessageBoxResult choice = mode == "Auto" ? MessageBoxResult.Yes : await AskAboutUpdate(update);
                if (choice == MessageBoxResult.Yes)
                    await UpdateNow(update);
                else if (choice == MessageBoxResult.No)
                    await UpdateAfterClosing(update);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error checking for updates");
            }
        }

        private static Task<MessageBoxResult> AskAboutUpdate(AppUpdater update)
        {
            return MessageBox.Show(Loc.Text("Update.Available", update.Version), Loc.Text("Update.Available.Title"), MessageBoxImage.Information,
                new MessageBoxButton(Loc.Text("Update.Now"), MessageBoxResult.Yes, true),
                new MessageBoxButton(Loc.Text("Update.Later"), MessageBoxResult.No),
                new MessageBoxButton(Loc.Text("Update.Never"), MessageBoxResult.Cancel));
        }

        /// <summary>Downloads the update while the app is blocked, then closes the app, installs the update and restarts.</summary>
        private async Task UpdateNow(AppUpdater update)
        {
            // the user can't reach the stop button while the app is blocked
            Instance.BotInstance?.StopStrategy(Loc.Text("Stop.Update"));
            var progress = ViewModelFactory.Current.Create<UpdateProgressViewModel>(update);
            await ShowUpdateProgress.Handle(progress);
            if (progress.Error != null)
            {
                _logger.LogError(progress.Error, "Error downloading update");
                await MessageBox.Show(Loc.Text("Update.Failed", progress.Error.Message), Loc.Text("Update.Failed.Title"), MessageBoxButtons.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>Downloads the update in the background. It is installed once the app closes.</summary>
        private async Task UpdateAfterClosing(AppUpdater update)
        {
            await update.DownloadAsync();
            update.ApplyOnExit(restart: false);
            _logger.LogDebug("Update downloaded, it will be installed when the app closes");
        }

        public void SaveUISettings()
        {
            if (!UISettings.Resetting)
            {
                if (Path.GetDirectoryName(uiSettingsFile)!=string.Empty && !Directory.Exists(Path.GetDirectoryName(uiSettingsFile)))
                    Directory.CreateDirectory(Path.GetDirectoryName(uiSettingsFile));

                File.WriteAllText(uiSettingsFile, JsonSerializer.Serialize(UISettings.Settings));
            }
        }

        internal static void ClearUiSettings()
        {
            if (File.Exists(uiSettingsFile))
                File.Delete(uiSettingsFile);
        }

        internal async Task CloseAsync()
        {
            if (Instance != null)
                await Instance.CloseAsync();
            SaveUISettings();
        }

        /// <summary>As <see cref="CloseAsync"/>, but blocks and waits less: for when the computer shuts down.</summary>
        internal void CloseNow()
        {
            Instance?.CloseNow();
            SaveUISettings();
        }
    }
}
