using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Charts;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using System;
using System.IO;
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
        /// <remarks>
        /// One pixel per unit on purpose: larger images, and the chart's own ExportAsync, come out with
        /// misplaced or unreadable text. Still so in Avalonia Charts 12.3.1.
        /// </remarks>
        public static byte[] ToPng(CartesianChart chart)
        {
            var size = new PixelSize((int)Math.Ceiling(chart.Bounds.Width), (int)Math.Ceiling(chart.Bounds.Height));
            if (size.Width < 1 || size.Height < 1)
                throw new InvalidOperationException("The chart is not visible.");

            using var drawn = new RenderTargetBitmap(size);
            var textMode = RenderOptions.GetTextRenderingMode(chart);
            // the usual text smoothing needs a background to draw on; without one it is unreadable
            RenderOptions.SetTextRenderingMode(chart, TextRenderingMode.Antialias);
            try
            {
                drawn.Render(chart);
            }
            finally
            {
                RenderOptions.SetTextRenderingMode(chart, textMode);
            }

            using var image = new RenderTargetBitmap(size);
            using (var context = image.CreateDrawingContext())
            {
                var area = new Rect(size.ToSize(1));
                context.FillRectangle(BackgroundOf(chart), area);
                context.DrawImage(drawn, area);
            }
            using var png = new MemoryStream();
            image.Save(png, new PngBitmapEncoderOptions());
            return png.ToArray();
        }

        /// <summary>The chart is transparent, so use the first solid background behind it.</summary>
        static IBrush BackgroundOf(Control chart)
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
