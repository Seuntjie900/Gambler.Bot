using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Gambler.Bot.Classes.SiteBrowser;
using Gambler.Bot.Classes.SiteClient;
using Gambler.Bot.Core.Sites;
using Microsoft.Extensions.Logging;

namespace Gambler.Bot.Core.Tests.Code;

/// <summary>
/// A window with the app's own browser in it, wired to a site the way the app's instance view does:
/// it collects the Cloudflare cookies, shows captchas and carries all the site's traffic.
/// </summary>
public sealed class LiveBrowser : IAsyncDisposable
{
    // Kept between runs so that sites logged in to by hand stay logged in. Separate from the app's.
    static readonly string ProfileFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gambler.Bot.LiveTests");

    static readonly Lazy<Task> Ui = new(StartUi);

    readonly Window _window;
    readonly SiteBrowser _browser;
    readonly BypassSession _bypass;
    readonly BrowserSiteClientFactory _clients;

    LiveBrowser(string title, ILogger logger)
    {
        _browser = new SiteBrowser(logger);
        _bypass = new BypassSession(_browser, logger);
        _clients = new BrowserSiteClientFactory(_browser, logger);

        var message = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        var done = new Button { Content = "Done", IsEnabled = false };
        var cancel = new Button { Content = "Cancel", IsEnabled = false };
        done.Click += (_, _) => _bypass.Finish();
        cancel.Click += (_, _) => _bypass.Cancel();

        void Show(string text, bool busy) => Dispatcher.UIThread.Post(() =>
        {
            message.Text = text;
            done.IsEnabled = cancel.IsEnabled = busy;
        });
        _bypass.Started += (_, e) => Show(e.Message + " Press Done once you are through.", true);
        _bypass.Finished += (_, _) => Show("Testing. Leave this window open.", false);
        _browser.CaptchaStarting += (_, _) => Show("Please complete the captcha below.", false);
        _browser.CaptchaFinished += (_, _) => Show("Testing. Leave this window open.", false);

        var bar = new DockPanel { Margin = new Thickness(8) };
        foreach (var button in new[] { cancel, done })
        {
            DockPanel.SetDock(button, Dock.Right);
            button.Margin = new Thickness(8, 0, 0, 0);
            bar.Children.Add(button);
        }
        bar.Children.Add(message);
        DockPanel.SetDock(bar, Dock.Top);

        var webView = new NativeWebView();
        webView.EnvironmentRequested += (_, e) =>
        {
            if (e is WindowsWebView2EnvironmentRequestedEventArgs windows)
                windows.UserDataFolder = ProfileFolder;
        };
        _browser.AttachWebView(webView);

        _window = new Window
        {
            Title = $"Live tests: {title}",
            Width = 1100,
            Height = 800,
            Content = new DockPanel { Children = { bar, webView } },
        };
    }

    public static async Task<LiveBrowser> OpenAsync(string title, ILogger logger)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Sites that need the browser can only be tested on Windows.");
        await Ui.Value;
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var browser = new LiveBrowser(title, logger);
            browser._window.Show();
            return browser;
        });
    }

    public void Attach(BaseSite site)
    {
        site.SiteClientFactory = _clients;
        site.OnBrowserBypassRequired = _bypass.StartAsync;
        site.OnCFCaptchaBypass = _browser.LoadCaptchaPageAsync;
        site.OnCodeRequired = AskForCode;
        site.ExecJS = async script => await _browser.ExecuteScriptAsync(script);
    }

    Task<string> AskForCode(string prompt) => Dispatcher.UIThread.InvokeAsync(async () =>
    {
        var code = new TextBox();
        var ok = new Button { Content = "Ok", IsDefault = true };
        var dialog = new Window
        {
            Title = _window.Title,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel { Margin = new Thickness(12), Spacing = 8, Children = { new TextBlock { Text = prompt }, code, ok } },
        };
        ok.Click += (_, _) => dialog.Close(code.Text);
        // closing the window instead cancels, which sites see as an empty code
        return await dialog.ShowDialog<string?>(_window) ?? "";
    });

    public async ValueTask DisposeAsync()
    {
        _bypass.Dispose();
        _clients.Dispose();
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            _browser.Dispose();
            _window.Close();
        });
    }

    /// <summary>Runs Avalonia on a thread of its own, once for the whole run.</summary>
    static Task StartUi()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                AppBuilder.Configure<BrowserApp>()
                    .UsePlatformDetect()
                    .AfterSetup(_ => Dispatcher.UIThread.Post(() => started.TrySetResult()))
                    .StartWithClassicDesktopLifetime(Array.Empty<string>(), ShutdownMode.OnExplicitShutdown);
            }
            catch (Exception e)
            {
                started.TrySetException(e);
            }
        })
        { IsBackground = true, Name = "Live test browser" };
        if (OperatingSystem.IsWindows())
            thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return started.Task;
    }

    sealed class BrowserApp : Application
    {
        public override void Initialize() => Styles.Add(new FluentTheme());
    }
}
