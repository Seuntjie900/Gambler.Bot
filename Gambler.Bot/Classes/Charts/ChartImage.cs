using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using System.Linq;

namespace Gambler.Bot.Classes.Charts
{
    /// <summary>Turns a chart on screen into an image.</summary>
    public static class ChartImage
    {
        /// <summary>
        /// Draws the chart as it looks now into a PNG, on the background it has on screen.
        /// Must be called on the UI thread.
        /// </summary>
        public static byte[] ToPng(BetChartControl chart) => chart.ToPng();

        /// <summary>The chart is transparent, so use the first solid background behind it.</summary>
        internal static ISolidColorBrush BackgroundOf(Control chart)
        {
            foreach (var brush in chart.GetVisualAncestors().Select(BackgroundBrush))
                if (brush is ISolidColorBrush { Color.A: 255, Opacity: 1 } solid)
                    return solid;
            return chart.ActualThemeVariant == ThemeVariant.Dark ? Brushes.Black : Brushes.White;
        }

        static IBrush? BackgroundBrush(Visual visual) => visual switch
        {
            Border border => border.Background,
            Panel panel => panel.Background,
            TemplatedControl control => control.Background,
            _ => null
        };
    }
}
