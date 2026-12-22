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
using Serilog;
using System.Reflection;
using ActiproSoftware.Extensions;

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
        internal static string GetVersion()
        {
            try
            {
                var mgr = AppUpdater.CreateManager();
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
                var mgr = AppUpdater.CreateManager();
                return mgr?.IsPortable ?? false;
            }
            catch (Exception ex)
            {
                return false;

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
                desktop.Exit += (_, _) => AppUpdater.OnAppExit();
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