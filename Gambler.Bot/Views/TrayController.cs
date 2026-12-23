using ActiproSoftware.UI.Avalonia.Controls;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using Gambler.Bot.Classes;
using Gambler.Bot.Common.Events;
using Gambler.Bot.Core.Events;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.ViewModels;
using Gambler.Bot.Views.Common;
using System;
using System.ComponentModel;
using System.Diagnostics;

namespace Gambler.Bot.Views
{
    /// <summary>
    /// The icon in the notification area, if the user turned it on: minimising then hides the window, the icon's
    /// menu starts and stops the bot, and what happens meanwhile is told in a message on the screen.
    /// </summary>
    sealed class TrayController : IDisposable
    {
        readonly Window _window;
        readonly InstanceViewModel _instance;
        readonly UISettings _settings;
        readonly NativeMenuItem _show = new(), _start = new(), _stop = new(), _exit = new();
        TrayIcon? _icon;
        WindowState _stateBefore = WindowState.Normal;

        public TrayController(Window window, InstanceViewModel instance, UISettings settings)
        {
            _window = window;
            _instance = instance;
            _settings = settings;
            _show.Click += (_, _) => ShowWindow();
            _start.Click += (_, _) => _instance.StartCommand.Execute(null);
            _stop.Click += (_, _) => _instance.StopCommand.Execute(null);
            _exit.Click += (_, _) => Exit();
            _window.PropertyChanged += Window_PropertyChanged;
            _settings.PropertyChanged += Settings_PropertyChanged;
            _instance.PropertyChanged += Instance_PropertyChanged;
            _instance.BotInstance.OnStopped += Bot_OnStopped;
            _instance.BotInstance.OnTransferFinished += Bot_OnTransferFinished;
            _instance.BotInstance.OnNotification += Bot_OnNotification;
            UpdateIcon();
        }

        static string Text(string key)
            => Application.Current?.TryGetResource("Localization.Tray." + key, null, out object? text) == true && text is string s ? s : key;

        void Settings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(UISettings.MinimizeToTray))
                UpdateIcon();
        }

        void UpdateIcon()
        {
            if (!_settings.MinimizeToTray)
            {
                _icon?.Dispose();
                _icon = null;
                return;
            }
            if (_icon != null)
                return;
            try
            {
                using var image = AssetLoader.Open(new Uri("avares://Gambler.Bot/Assets/Images/logo3.png"));
                _icon = new TrayIcon
                {
                    Icon = new WindowIcon(image),
                    ToolTipText = "Gambler.Bot",
                    Menu = new NativeMenu { Items = { _show, new NativeMenuItemSeparator(), _start, _stop, new NativeMenuItemSeparator(), _exit } },
                    IsVisible = true,
                };
                _icon.Clicked += (_, _) => ShowWindow();
                UpdateMenu();
            }
            catch (Exception e)
            {
                // without an icon there is no way back to a hidden window, so it is then only minimised
                Trace.TraceError("No tray icon: " + e);
                _icon = null;
            }
        }

        void Instance_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(InstanceViewModel.CanStart) or nameof(InstanceViewModel.Running))
                Dispatcher.UIThread.Post(UpdateMenu);
        }

        void UpdateMenu()
        {
            _show.Header = Text("Show");
            _start.Header = Text("Start");
            _stop.Header = Text("Stop");
            _exit.Header = Text("Exit");
            _start.IsEnabled = _instance.CanStart;
            _stop.IsEnabled = _instance.Running;
            if (_icon != null)
                _icon.ToolTipText = "Gambler.Bot - " + Text(_instance.Running ? "Running" : "Stopped");
        }

        void Window_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property != Window.WindowStateProperty)
                return;
            if (_window.WindowState != WindowState.Minimized)
                _stateBefore = _window.WindowState;
            else if (_icon != null)
                // posted: the window is still busy minimising
                Dispatcher.UIThread.Post(() =>
                {
                    if (_icon == null || _window.WindowState != WindowState.Minimized || !_window.IsVisible)
                        return;
                    _window.Hide();
                    UpdateMenu();
                    ShowMessage(Text(_instance.Running ? "StillRunning" : "InTray"));
                });
        }

        /// <summary>Brings the window back, if it was hidden or minimised.</summary>
        public void ShowWindow()
        {
            if (!_window.IsVisible)
                _window.Show();
            if (_window.WindowState == WindowState.Minimized)
                _window.WindowState = _stateBefore;
            _window.Activate();
        }

        async void Exit()
        {
            // the window saves everything while it closes, and shows the question
            ShowWindow();
            if (_instance.Running && await MessageBox.Show(Text("ConfirmExit"), "Gambler.Bot", MessageBoxButtons.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;
            _window.Close();
        }

        void Bot_OnStopped(object? sender, GenericEventArgs e) => ShowMessage(Text("BotStopped") + " " + e.Message);

        void Bot_OnTransferFinished(object? sender, GenericEventArgs e) => ShowMessage(e.Message);

        void Bot_OnNotification(object? sender, NotificationEventArgs e)
        {
            // the window shows these itself, but nobody sees that while it is hidden
            if (e.NotificationTrigger.Action == TriggerAction.Popup)
                ShowMessage(e.NotificationTrigger.ToString() ?? "");
        }

        /// <summary>Shows a message on the screen while the window is hidden. The bot calls this from its own thread.</summary>
        void ShowMessage(string message) => Dispatcher.UIThread.Post(() =>
        {
            if (!_window.IsVisible)
                ToastWindow.ShowMessage("Gambler.Bot", message, ShowWindow);
        });

        public void Dispose()
        {
            _window.PropertyChanged -= Window_PropertyChanged;
            _settings.PropertyChanged -= Settings_PropertyChanged;
            _instance.PropertyChanged -= Instance_PropertyChanged;
            _instance.BotInstance.OnStopped -= Bot_OnStopped;
            _instance.BotInstance.OnTransferFinished -= Bot_OnTransferFinished;
            _instance.BotInstance.OnNotification -= Bot_OnNotification;
            _icon?.Dispose();
            _icon = null;
            ToastWindow.CloseCurrent();
        }
    }
}
