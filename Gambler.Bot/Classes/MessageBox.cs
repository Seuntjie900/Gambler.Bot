using Gambler.Bot.Classes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Optris.Icons.Avalonia;
using System.Linq;
using System.Threading.Tasks;

namespace Gambler.Bot.Classes
{
    public enum MessageBoxButtons { OK, YesNo }
    public enum MessageBoxImage { None, Information, Warning, Error }
    public enum MessageBoxResult { None, OK, Cancel, Yes, No }

    /// <summary>A button in a <see cref="MessageBox"/>.</summary>
    /// <param name="IsDefault">Pressed by Enter.</param>
    public record MessageBoxButton(string Text, MessageBoxResult Result, bool IsDefault = false);

    /// <summary>Shows a message in its own window and waits for the answer.</summary>
    public static class MessageBox
    {
        public static Task<MessageBoxResult> Show(string text, string title,
            MessageBoxButtons buttons = MessageBoxButtons.OK, MessageBoxImage image = MessageBoxImage.None)
            => buttons == MessageBoxButtons.YesNo
                ? Show(text, title, image, new MessageBoxButton(Loc.Text("Common.Yes"), MessageBoxResult.Yes, true), new MessageBoxButton(Loc.Text("Common.No"), MessageBoxResult.No))
                : Show(text, title, image, new MessageBoxButton(Loc.Text("Common.Ok"), MessageBoxResult.OK, true));

        /// <summary>Shows a message with its own set of buttons. Closing the window or pressing Escape gives <see cref="MessageBoxResult.None"/>.</summary>
        public static Task<MessageBoxResult> Show(string text, string title, MessageBoxImage image, params MessageBoxButton[] buttons)
            => Dispatcher.UIThread.CheckAccess()
                ? ShowWindow(text, title, image, buttons)
                : Dispatcher.UIThread.InvokeAsync(() => ShowWindow(text, title, image, buttons));

        static async Task<MessageBoxResult> ShowWindow(string text, string title, MessageBoxImage image, MessageBoxButton[] buttons)
        {
            var result = MessageBoxResult.None;
            var window = new Window
            {
                Title = title,
                SizeToContent = SizeToContent.WidthAndHeight,
                MinWidth = 300,
                MaxWidth = 640,
                CanResize = false,
                CanMinimize = false,
                CanMaximize = false,
            };

            var message = new DockPanel { Margin = new Thickness(20, 20, 20, 12) };
            if (image != MessageBoxImage.None)
            {
                var icon = new Icon
                {
                    Value = image switch
                    {
                        MessageBoxImage.Error => "mdi-alert-circle",
                        MessageBoxImage.Warning => "mdi-alert",
                        _ => "mdi-information"
                    },
                    Foreground = image switch
                    {
                        MessageBoxImage.Error => Brushes.Firebrick,
                        MessageBoxImage.Warning => Brushes.DarkOrange,
                        _ => Brushes.DodgerBlue
                    },
                    FontSize = 32,
                    Margin = new Thickness(0, 0, 14, 0),
                    VerticalAlignment = VerticalAlignment.Top,
                };
                DockPanel.SetDock(icon, Dock.Left);
                message.Children.Add(icon);
            }
            message.Children.Add(new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });

            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8,
                Margin = new Thickness(20, 0, 20, 16),
            };
            foreach (var button in buttons)
            {
                var control = new Button
                {
                    Content = button.Text,
                    IsDefault = button.IsDefault,
                    MinWidth = 80,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                };
                if (button.IsDefault)
                {
                    control.Classes.Add("accent");
                    window.Opened += (_, _) => control.Focus();
                }
                control.Click += (_, _) =>
                {
                    result = button.Result;
                    window.Close();
                };
                row.Children.Add(control);
            }
            window.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape)
                    window.Close();
            };
            window.Content = new StackPanel { Children = { message, row } };

            if (Owner() is Window owner)
            {
                window.Icon = owner.Icon;
                window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                await window.ShowDialog(owner);
            }
            else
            {
                // no window to belong to, such as when the app sits in the tray
                window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                var closed = new TaskCompletionSource();
                window.Closed += (_, _) => closed.SetResult();
                window.Show();
                await closed.Task;
            }
            return result;
        }

        /// <summary>The window in use, else the main window. A hidden window can't own a dialog.</summary>
        static Window? Owner()
        {
            if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
                return null;
            var owner = desktop.Windows.LastOrDefault(w => w.IsActive) ?? desktop.MainWindow;
            return owner?.IsVisible == true ? owner : null;
        }
    }
}
