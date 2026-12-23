using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using System;

namespace Gambler.Bot.Views.Common
{
    /// <summary>
    /// A message in the corner of the screen that goes away by itself, for when the bot has no window to show
    /// it in. Avalonia's tray icon cannot show balloons.
    /// </summary>
    public sealed class ToastWindow : Window
    {
        static ToastWindow? _current;

        ToastWindow(string title, string message, Action clicked)
        {
            Title = title;
            Width = 340;
            SizeToContent = SizeToContent.Height;
            WindowDecorations = Avalonia.Controls.WindowDecorations.BorderOnly;
            CanResize = false;
            ShowInTaskbar = false;
            // must not take the focus from what the user is doing
            ShowActivated = false;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Content = new StackPanel
            {
                Margin = new Thickness(14),
                Spacing = 6,
                Children =
                {
                    new TextBlock { Text = title, FontWeight = FontWeight.Bold },
                    new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxLines = 5, TextTrimming = TextTrimming.WordEllipsis },
                },
            };
            PointerPressed += (_, _) =>
            {
                Close();
                clicked();
            };
            Opened += (_, _) => MoveToCorner();
            SizeChanged += (_, _) => MoveToCorner();
            Closed += (_, _) =>
            {
                if (_current == this)
                    _current = null;
            };
        }

        void MoveToCorner()
        {
            if ((Screens.Primary ?? Screens.ScreenFromWindow(this)) is not { } screen)
                return;
            PixelSize size = PixelSize.FromSize(FrameSize ?? ClientSize, screen.Scaling);
            Position = screen.WorkingArea.BottomRight - new PixelVector(size.Width + 12, size.Height + 12);
        }

        /// <summary>Takes the message away, so that it does not keep the app open.</summary>
        public static void CloseCurrent() => _current?.Close();

        /// <summary>Shows a message, instead of the one still showing if there is one.</summary>
        public static void ShowMessage(string title, string message, Action clicked)
        {
            CloseCurrent();
            var toast = _current = new ToastWindow(title, message, clicked);
            toast.Show();
            DispatcherTimer.RunOnce(toast.Close, TimeSpan.FromSeconds(6));
        }
    }

}
