using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using ReactiveUI.Avalonia;
using Gambler.Bot.ViewModels.Common;

namespace Gambler.Bot.Views.Common
{
    public partial class ConsoleView : ReactiveUserControl<ConsoleViewModel>
    {
        // new lines scroll into view, unless the user scrolled up to read
        bool atEnd = true;

        public ConsoleView()
        {
            InitializeComponent();
            txtCommand.AddHandler(InputElement.KeyDownEvent, TextBox_KeyDown, RoutingStrategies.Tunnel);
        }

        private void TextBox_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyModifiers != KeyModifiers.None)
                return;
            var text = txtCommand.Text ?? "";
            int caret = System.Math.Clamp(txtCommand.CaretIndex, 0, text.Length);
            if (e.Key == Key.Enter)
                Run();
            // in a command of several lines the arrows first move through its lines
            else if (e.Key == Key.Up && !text[..caret].Contains('\n'))
                Navigate(true);
            else if (e.Key == Key.Down && !text[caret..].Contains('\n'))
                Navigate(false);
            else
                return;
            e.Handled = true;
        }

        void Run()
        {
            atEnd = true;
            Scroller.ScrollToEnd(); // a full console stays as high, so new lines alone would not scroll it
            ViewModel?.ExecuteCommand();
        }

        void Navigate(bool up)
        {
            ViewModel?.NavigateCommand(up);
            txtCommand.CaretIndex = txtCommand.Text?.Length ?? 0;
        }

        void Run_Click(object? sender, RoutedEventArgs e)
        {
            Run();
            txtCommand.Focus();
        }

        void Clear_Click(object? sender, RoutedEventArgs e) => ViewModel?.Clear();

        async void Copy_Click(object? sender, RoutedEventArgs e)
        {
            if (ViewModel != null && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
                await clipboard.SetTextAsync(ViewModel.HistoryString);
        }

        void Scroller_ScrollChanged(object? sender, ScrollChangedEventArgs e)
        {
            if (e.ExtentDelta.Y != 0 || e.ViewportDelta.Y != 0)
            {
                if (atEnd)
                    Scroller.ScrollToEnd();
            }
            else
                atEnd = Scroller.Offset.Y >= Scroller.Extent.Height - Scroller.Viewport.Height - 2;
        }
    }
}
