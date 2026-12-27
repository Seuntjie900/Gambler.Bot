using Avalonia;
using Avalonia.Controls;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gambler.Bot.Controls
{
    /// <summary>
    /// Puts its children side by side, moves those that don't fit to a next row, and stretches the last one of each
    /// row to fill it.
    /// </summary>
    public class CardPanel : Panel
    {
        public static readonly StyledProperty<double> SpacingProperty = AvaloniaProperty.Register<CardPanel, double>(nameof(Spacing), 6);

        static CardPanel() => AffectsMeasure<CardPanel>(SpacingProperty);

        /// <summary>The space between children, in both directions.</summary>
        public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

        /// <summary>The width each child needs to show everything.</summary>
        Dictionary<Control, double> natural = new();

        protected override Size MeasureOverride(Size available)
        {
            double width = 0, height = 0;
            foreach (var child in Children)
                child.Measure(Size.Infinity);
            // kept for arranging: measuring again below changes the sizes the children ask for
            natural = Children.ToDictionary(c => c, c => c.DesiredSize.Width);
            var rows = Rows(available.Width);
            foreach (var row in rows)
            {
                double used = 0;
                foreach (var (child, x, childWidth) in row)
                {
                    child.Measure(new Size(childWidth, double.PositiveInfinity));
                    used = x + (double.IsInfinity(childWidth) ? child.DesiredSize.Width : childWidth);
                }
                width = Math.Max(width, used);
                height += row.Max(c => c.Child.DesiredSize.Height);
            }
            return new Size(width, height + Spacing * Math.Max(0, rows.Count - 1));
        }

        protected override Size ArrangeOverride(Size final)
        {
            double y = 0;
            foreach (var row in Rows(final.Width))
            {
                double height = row.Max(c => c.Child.DesiredSize.Height);
                foreach (var (child, x, width) in row)
                    child.Arrange(new Rect(x, y, width, height));
                y += height + Spacing;
            }
            return final;
        }

        List<List<(Control Child, double X, double Width)>> Rows(double available)
        {
            var rows = new List<List<(Control Child, double X, double Width)>>();
            double x = 0;
            foreach (var child in Children.Where(c => c.IsVisible))
            {
                double width = Math.Min(natural.GetValueOrDefault(child, child.MinWidth), available);
                if (rows.Count == 0 || x + width > available)
                {
                    rows.Add(new());
                    x = 0;
                }
                rows[^1].Add((child, x, width));
                x += width + Spacing;
            }
            foreach (var row in rows)
                row[^1] = (row[^1].Child, row[^1].X, available - row[^1].X);
            return rows;
        }
    }
}
