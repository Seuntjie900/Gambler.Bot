using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using LiveChartsCore.SkiaSharpView.Avalonia;
using LiveChartsCore.SkiaSharpView.Drawing;
using SkiaSharp;
using System;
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
        /// This draws the chart's own canvas. Avalonia's RenderTargetBitmap puts LiveCharts' drawing in the wrong
        /// place, and LiveCharts' SKCartesianChart ignores the size and background when given a chart on screen.
        /// </remarks>
        /// <param name="scale">Image pixels per chart unit; more than 1 keeps small charts sharp.</param>
        public static byte[] ToPng(CartesianChart chart, float scale = 2)
        {
            int width = (int)Math.Ceiling(chart.Bounds.Width * scale);
            int height = (int)Math.Ceiling(chart.Bounds.Height * scale);
            if (width < 1 || height < 1)
                throw new InvalidOperationException("The chart is not visible.");

            var background = BackgroundOf(chart);
            using var surface = SKSurface.Create(new SKImageInfo(width, height))
                ?? throw new InvalidOperationException($"Could not create a {width}x{height} image.");
            surface.Canvas.Clear(background);
            surface.Canvas.Scale(scale);

            var canvas = chart.CoreChart.Canvas;
            canvas.DrawFrame(new SkiaSharpDrawingContext(canvas, surface.Canvas, background));
            // Drawing marks the canvas as up to date, so have the one on screen drawn again too.
            canvas.Invalidate();

            using var image = surface.Snapshot();
            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            return png.ToArray();
        }

        /// <summary>The chart is transparent, so use the first solid background behind it.</summary>
        static SKColor BackgroundOf(Control chart)
        {
            foreach (var brush in chart.GetVisualAncestors().Select(BackgroundBrush))
                if (brush is ISolidColorBrush { Color.A: 255, Opacity: 1 } solid)
                    return new SKColor(solid.Color.R, solid.Color.G, solid.Color.B);
            return chart.ActualThemeVariant == ThemeVariant.Dark ? SKColors.Black : SKColors.White;
        }

        static IBrush BackgroundBrush(Visual visual) => visual switch
        {
            Border border => border.Background,
            Panel panel => panel.Background,
            TemplatedControl control => control.Background,
            _ => null
        };
    }
}
