using Avalonia;
using Avalonia.Controls;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gambler.Bot.Controls
{
    /// <summary>Puts its children in as many equally wide columns as fit. The children of a row are equally high.</summary>
    public class CardGrid : Panel
    {
        public static readonly StyledProperty<double> MinCardWidthProperty = AvaloniaProperty.Register<CardGrid, double>(nameof(MinCardWidth), 270);
        public static readonly StyledProperty<double> SpacingProperty = AvaloniaProperty.Register<CardGrid, double>(nameof(Spacing), 12);

        static CardGrid() => AffectsMeasure<CardGrid>(MinCardWidthProperty, SpacingProperty);

        public double MinCardWidth { get => GetValue(MinCardWidthProperty); set => SetValue(MinCardWidthProperty, value); }
        /// <summary>The space between children, in both directions.</summary>
        public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

        (int Columns, double CardWidth) Columns(double width)
        {
            if (double.IsInfinity(width))
                return (Math.Max(1, Children.Count), MinCardWidth);
            int columns = Math.Max(1, (int)((width + Spacing) / (MinCardWidth + Spacing)));
            // whole pixels, or rounding cuts off the edge of the last card
            return (columns, Math.Max(0, Math.Floor((width - Spacing * (columns - 1)) / columns)));
        }

        IEnumerable<Control[]> Rows(int columns) => Children.Where(c => c.IsVisible).Chunk(columns);

        protected override Size MeasureOverride(Size available)
        {
            var (columns, cardWidth) = Columns(available.Width);
            double height = 0;
            foreach (var row in Rows(columns))
            {
                foreach (var card in row)
                    card.Measure(new Size(cardWidth, double.PositiveInfinity));
                height += (height > 0 ? Spacing : 0) + row.Max(c => c.DesiredSize.Height);
            }
            return new Size(columns * cardWidth + Spacing * (columns - 1), height);
        }

        protected override Size ArrangeOverride(Size final)
        {
            var (columns, cardWidth) = Columns(final.Width);
            double y = 0;
            foreach (var row in Rows(columns))
            {
                double height = row.Max(c => c.DesiredSize.Height);
                for (int i = 0; i < row.Length; i++)
                    row[i].Arrange(new Rect(i * (cardWidth + Spacing), y, cardWidth, height));
                y += height + Spacing;
            }
            return final;
        }
    }
}
