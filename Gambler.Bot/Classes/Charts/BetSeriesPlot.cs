using ScottPlot;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gambler.Bot.Classes.Charts
{
    /// <summary>Draws one <see cref="BetSeries"/> on a ScottPlot chart.</summary>
    /// <remarks>
    /// Charts are drawn on the render thread while bets are added on the UI thread, so this draws from a copy.
    /// Change it only while holding the plot's Sync lock.
    /// </remarks>
    sealed class BetSeriesPlot : IPlottable
    {
        /// <summary>With more points than this the dots run into each other, so only the line is drawn.</summary>
        const int MaxDots = 2000;
        const float DotRadius = 2;
        const double HalfBar = 0.45;

        static readonly SKColor WinColour = new(0, 128, 0);
        static readonly SKColor LossColour = new(255, 0, 0);

        readonly record struct Dot(float X, float Y, bool Win);

        public BetSeries Series { get; }
        public SimpleDataPoint[] Points { get; private set; } = Array.Empty<SimpleDataPoint>();
        /// <summary>The lowest and highest value drawn. Null without points.</summary>
        public (double Min, double Max)? ValueRange { get; private set; }

        public bool IsVisible { get; set; } = true;
        public IAxes Axes { get; set; } = new Axes();

        readonly SKColor colour;

        readonly bool log;

        /// <param name="log">Draws the values on a <see cref="LogScale"/>.</param>
        public BetSeriesPlot(BetSeries series, bool log = false)
        {
            Series = series;
            this.log = log;
            colour = new SKColor(series.Colour.R, series.Colour.G, series.Colour.B);
        }

        /// <summary>True when the space down to zero is filled.</summary>
        public bool IsFilled => Series.Kind != BetSeriesKind.Line;

        public void SetPoints(SimpleDataPoint[] points)
        {
            Points = points;
            ValueRange = null;
            if (points.Length == 0)
                return;
            double min = IsFilled ? 0 : double.MaxValue, max = IsFilled ? 0 : double.MinValue;
            foreach (var point in points)
            {
                double value = Drawn(point);
                min = Math.Min(min, value);
                max = Math.Max(max, value);
            }
            ValueRange = (min, max);
        }

        /// <summary>The height a point is drawn at.</summary>
        double Drawn(SimpleDataPoint point)
        {
            double value = Series.Kind switch
            {
                BetSeriesKind.AboveZero => Math.Max(0, point.Value),
                BetSeriesKind.BelowZero => Math.Min(0, point.Value),
                _ => point.Value
            };
            return log ? LogScale.Position(value) : value;
        }

        /// <summary>The point closest to a place on the bottom axis.</summary>
        public SimpleDataPoint? Nearest(double x)
        {
            if (Points.Length == 0)
                return null;
            int low = 0, high = Points.Length - 1;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (Points[middle].Argument < x)
                    low = middle + 1;
                else
                    high = middle;
            }
            return low > 0 && x - Points[low - 1].Argument < Points[low].Argument - x ? Points[low - 1] : Points[low];
        }

        // the control sets the axes itself
        public AxisLimits GetAxisLimits() => AxisLimits.NoLimits;

        public IEnumerable<LegendItem> LegendItems
        {
            get
            {
                var item = new LegendItem { LabelText = ChartText.ForPlot(Series.NameText), Plottable = this };
                var shown = new Color(colour.Red, colour.Green, colour.Blue);
                if (Series.Kind is BetSeriesKind.Line or BetSeriesKind.Area)
                {
                    item.LineColor = shown;
                    item.LineWidth = 2;
                    item.LinePattern = Series.Dashed ? LinePattern.Dashed : LinePattern.Solid;
                }
                else
                    item.FillColor = shown.WithAlpha(Series.Kind == BetSeriesKind.Bars ? 1 : Series.FillOpacity);
                return LegendItem.Single(item);
            }
        }

        public void Render(RenderPack rp)
        {
            if (Points.Length == 0)
                return;
            using var paint = new SKPaint { IsAntialias = true, Color = colour };
            if (Series.Kind == BetSeriesKind.Bars)
            {
                DrawBars(rp.Canvas, paint);
                return;
            }
            var line = Line(rp.DataRect.Width);
            if (IsFilled)
                Fill(rp.Canvas, paint, line);
            if (Series.Kind is BetSeriesKind.Line or BetSeriesKind.Area)
                Stroke(rp.Canvas, paint, line);
            if (Series.ShowPoints && Points.Length <= MaxDots)
                foreach (var dot in line)
                {
                    paint.Style = SKPaintStyle.Fill;
                    paint.Color = ColourOf(dot);
                    rp.Canvas.DrawCircle(dot.X, dot.Y, DotRadius, paint);
                }
        }

        SKColor ColourOf(Dot dot) => !Series.ColourByWin ? colour : dot.Win ? WinColour : LossColour;

        /// <summary>
        /// The points in pixels. With many points per pixel, each column keeps only its first, lowest, highest and
        /// last one, which looks the same and keeps drawing fast however many bets there are.
        /// </summary>
        List<Dot> Line(float width)
        {
            var all = Points.Select(p => new Dot(Axes.GetPixelX(p.Argument), Axes.GetPixelY(Drawn(p)), p.Win));
            if (Points.Length <= Math.Max(MaxDots, 4 * width))
                return all.ToList();

            var result = new List<Dot>();
            var column = new List<Dot>();
            foreach (var dot in all)
            {
                if (column.Count > 0 && (int)column[0].X != (int)dot.X)
                    EndColumn();
                column.Add(dot);
            }
            EndColumn();
            return result;

            void EndColumn()
            {
                int low = 0, high = 0, last = column.Count - 1;
                for (int i = 1; i <= last; i++)
                {
                    if (column[i].Y < column[low].Y) low = i;
                    if (column[i].Y > column[high].Y) high = i;
                }
                foreach (int i in new SortedSet<int> { 0, low, high, last })
                    result.Add(column[i]);
                column.Clear();
            }
        }

        void Stroke(SKCanvas canvas, SKPaint paint, List<Dot> line)
        {
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = Series.Dashed ? 1.5f : 1;
            using var dashes = Series.Dashed ? SKPathEffect.CreateDash(new float[] { 9, 6 }, 0) : null;
            paint.PathEffect = dashes;
            if (Series.ColourByWin)
            {
                // a point colours the piece of line leading up to it
                DrawPieces(true);
                DrawPieces(false);
            }
            else
            {
                using var path = new SKPath();
                path.MoveTo(line[0].X, line[0].Y);
                foreach (var dot in line)
                    path.LineTo(dot.X, dot.Y);
                canvas.DrawPath(path, paint);
            }
            paint.PathEffect = null;

            void DrawPieces(bool win)
            {
                using var path = new SKPath();
                bool joined = false;
                for (int i = 1; i < line.Count; i++)
                {
                    if (line[i].Win == win)
                    {
                        if (!joined)
                            path.MoveTo(line[i - 1].X, line[i - 1].Y);
                        path.LineTo(line[i].X, line[i].Y);
                    }
                    joined = line[i].Win == win;
                }
                paint.Color = win ? WinColour : LossColour;
                canvas.DrawPath(path, paint);
            }
        }

        void Fill(SKCanvas canvas, SKPaint paint, List<Dot> line)
        {
            float zero = Axes.GetPixelY(0);
            using var path = new SKPath();
            path.MoveTo(line[0].X, zero);
            foreach (var dot in line)
                path.LineTo(dot.X, dot.Y);
            path.LineTo(line[^1].X, zero);
            path.Close();
            paint.Style = SKPaintStyle.Fill;
            paint.Color = colour.WithAlpha((byte)Math.Round(Series.FillOpacity * 255));
            canvas.DrawPath(path, paint);
            paint.Color = colour;
        }

        void DrawBars(SKCanvas canvas, SKPaint paint)
        {
            float zero = Axes.GetPixelY(0);
            foreach (var point in Points.Where(p => p.Value != 0))
            {
                float top = Axes.GetPixelY(Drawn(point));
                canvas.DrawRect(new SKRect(Axes.GetPixelX(point.Argument - HalfBar), Math.Min(top, zero),
                    Axes.GetPixelX(point.Argument + HalfBar), Math.Max(top, zero)), paint);
            }
        }
    }
}
