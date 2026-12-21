using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Gambler.Bot.Classes;
using Gambler.Bot.ViewModels;
using Gambler.Bot.Views;
using Microsoft.Extensions.DependencyInjection;
using System;
using Microsoft.Extensions.Logging;
using Gambler.Bot.ViewModels.Common;
using Microsoft.Extensions.Configuration;
using Projektanker.Icons.Avalonia.MaterialDesign;
using Projektanker.Icons.Avalonia;
using Velopack;
using System.Threading.Tasks;
using Serilog;
using Velopack.Sources;
using System.Reflection;
using ActiproSoftware.Extensions;
using System.IO;

namespace Gambler.Bot
{
    public partial class App : Application
    {
        public IServiceProvider ServiceProvider { get; private set; }

        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
#if DEBUG
            this.AttachDeveloperTools();
#endif

            // Workaround for default ToggleThemeButton theme in Actipro Avalonia v24.1.0
            _ = ActiproSoftware.Properties.Shared.AssemblyInfo.Instance;
            
        }
        internal static async Task<bool> HasUpdate()
        {
            var mgr = new UpdateManager(new GithubSource("https://github.com/Seuntjie900/Gambler.Bot", null, false));

            // check for new version
            var newVersion = await mgr.CheckForUpdatesAsync();
            return newVersion != null;               
        }
        internal static async Task UpdateMyApp()
        {
            // Check if we're in portable mode and move data files before updating
            if (IsPortable())
            {
                MoveDataFilesUpOneDirectory();
            }

            var mgr = new UpdateManager(new GithubSource("https://github.com/Seuntjie900/Gambler.Bot", null, false));

            // check for new version
            var newVersion = await mgr.CheckForUpdatesAsync();
            if (newVersion == null)
                return; // no update available

            // download new version
            await mgr.DownloadUpdatesAsync(newVersion);

            // install new version and restart app
            mgr.ApplyUpdatesAndRestart(newVersion);
        }
        internal static string GetVersion()
        {
            try
            {
                var mgr = new UpdateManager(new GithubSource("https://github.com/Seuntjie900/Gambler.Bot", null, false));
                return (mgr.CurrentVersion?.ToFullString() ?? Assembly.GetExecutingAssembly().GetFileVersion().ToString());
            }
            catch (Exception ex)
            {
                return Assembly.GetExecutingAssembly().GetFileVersion().ToString();
            }
            
        }
        internal static bool IsPortable()
        {
            try
            {
                var mgr = new UpdateManager(new GithubSource("https://github.com/Seuntjie900/Gambler.Bot", null, false));
                return mgr?.IsPortable ?? false;
            }
            catch (Exception ex)
            {
                return false;

            }
        }

        /// <summary>
        /// Moves data files one directory up when in portable mode
        /// </summary>
        private static void MoveDataFilesUpOneDirectory()
        {
            try
            {
                // Get the current executable directory
                string currentDir = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
                
                // Get the parent directory (one level up)
                string parentDir = Path.GetDirectoryName(currentDir);
                
                if (string.IsNullOrEmpty(parentDir))
                    return;
                
                // Check if we're in portable mode by checking for a marker file or similar
                // For now, just move files from current directory to parent
                
                // Define the file extensions to look for
                string[] fileExtensions = { "*.json", "*.betset", "*.siteset", "*.db" };
                
                foreach (string extension in fileExtensions)
                {
                    string[] files = Directory.GetFiles(currentDir, extension);
                    
                    foreach (string file in files)
                    {
                        try
                        {
                            // Get the filename
                            string fileName = Path.GetFileName(file);
                            
                            // Define the destination path (one directory up)
                            string destPath = Path.Combine(parentDir, fileName);
                            
                            // Only move if the file doesn't already exist at destination
                            if (!File.Exists(destPath))
                            {
                                File.Move(file, destPath);
                            }
                        }
                        catch (Exception ex)
                        {
                            // Log error but continue with other files
                            Log.Logger.Error(ex, "Error moving data file {FileName}", file);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Logger.Error(ex, "Error in MoveDataFilesUpOneDirectory");
            }
        }

        public override void OnFrameworkInitializationCompleted()
        {
            // posted updates let the bot carry on at once; invoked ones make it wait for the screen
            UiThread.Configure(new AvaloniaUiDispatcher(), () => UISettings.Settings?.AsyncUIUpdates ?? false);

            var services = new ServiceCollection();
            ConfigureServices(services);

            ServiceProvider = services.BuildServiceProvider();
            ViewModelFactory.Current = ServiceProvider.GetRequiredService<IViewModelFactory>();
            if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                //var logger = ServiceProvider.GetService<ILogger<MainWindowViewModel>>();
                desktop.MainWindow = new MainWindow { DataContext = ViewModelFactory.Current.Create<MainWindowViewModel>(), };
            } else if(ApplicationLifetime is ISingleViewApplicationLifetime singleViewPlatform)
            {
                singleViewPlatform.MainView = new MainView
                {
                    DataContext = ViewModelFactory.Current.Create<MainWindowViewModel>()
                };
            }

            base.OnFrameworkInitializationCompleted();
        }

        private void ConfigureServices(IServiceCollection services)
        {
            
            IconProvider.Current.Register<MaterialDesignIconProvider>();
            services.AddLogging(configure => configure.AddSerilog().AddConsole().SetMinimumLevel(LogLevel.Debug).AddDebug());
            // view models and the bot are created through the factory: one logger per class, and
            // any other constructor parameters come from this container
            services.AddSingleton<IViewModelFactory, ViewModelFactory>();
        }
    }
}