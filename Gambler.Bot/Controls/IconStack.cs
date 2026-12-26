using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gambler.Bot.Controls
{
    /// <summary>Something shown as a round icon. Shows the first letter of the name if there is no icon.</summary>
    public interface INamedIcon
    {
        string Name { get; }
        IImage? Icon { get; }
    }

    /// <summary>A row of overlapping round icons. What does not fit goes behind a "+5" button, which lists all of them.</summary>
    public class IconStack : Panel
    {
        public static readonly StyledProperty<IReadOnlyList<INamedIcon>?> ItemsProperty =
            AvaloniaProperty.Register<IconStack, IReadOnlyList<INamedIcon>?>(nameof(Items));
        public static readonly StyledProperty<int> MaxCountProperty =
            AvaloniaProperty.Register<IconStack, int>(nameof(MaxCount), int.MaxValue);
        public static readonly StyledProperty<IBrush?> RingBrushProperty =
            AvaloniaProperty.Register<IconStack, IBrush?>(nameof(RingBrush));

        const double Size = 28;
        // room for "+162"
        const double MoreWidth = Size * 1.5;
        const double Step = Size * 0.7;

        static readonly IBrush[] LetterColours =
            { Brushes.SteelBlue, Brushes.SeaGreen, Brushes.IndianRed, new SolidColorBrush(Color.FromRgb(0xB8, 0x50, 0x0F)), Brushes.SlateBlue, Brushes.Teal };

        Button? more;
        int shown;

        public IReadOnlyList<INamedIcon>? Items { get => GetValue(ItemsProperty); set => SetValue(ItemsProperty, value); }
        /// <summary>Most icons to show in the row.</summary>
        public int MaxCount { get => GetValue(MaxCountProperty); set => SetValue(MaxCountProperty, value); }
        /// <summary>The colour of the edge around each icon.</summary>
        public IBrush? RingBrush { get => GetValue(RingBrushProperty); set => SetValue(RingBrushProperty, value); }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == ItemsProperty)
                Build();
            else if (change.Property == MaxCountProperty)
                InvalidateMeasure();
        }

        void Build()
        {
            Children.Clear();
            more = null;
            if (Items is not { Count: > 0 } items)
                return;
            foreach (var item in items)
                Children.Add(CreateIcon(item));
            more = new Button
            {
                Width = MoreWidth,
                Height = Size,
                MinHeight = 0,
                FontSize = 11,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(Size / 2),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            more.Click += (_, _) => ShowAll();
            Children.Add(more);
        }

        Control CreateIcon(INamedIcon item)
        {
            var icon = new Border
            {
                Width = Size,
                Height = Size,
                CornerRadius = new CornerRadius(Size / 2),
                BorderThickness = new Thickness(2),
                ClipToBounds = true,
                [!Border.BorderBrushProperty] = this[!RingBrushProperty],
            };
            if (item.Icon != null)
            {
                icon.Child = new Image { Source = item.Icon };
                // icons with see-through parts would show the one they overlap
                icon[!Border.BackgroundProperty] = this[!RingBrushProperty];
            }
            else
            {
                string letter = item.Name.Length > 0 ? item.Name[..1].ToUpperInvariant() : "?";
                icon.Background = LetterColours[letter[0] % LetterColours.Length];
                icon.Child = new TextBlock
                {
                    Text = letter,
                    Foreground = Brushes.White,
                    FontSize = 13,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                };
            }
            ToolTip.SetTip(icon, item.Name);
            return icon;
        }

        void ShowAll()
        {
            // all of them, with their names: a letter for an icon doesn't say much
            var all = new WrapPanel { Width = 360, ItemWidth = 90, LineSpacing = 4 };
            foreach (var item in Items!)
                all.Children.Add(new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Children =
                    {
                        CreateIcon(item),
                        new TextBlock { Text = item.Name.ToUpperInvariant(), MaxWidth = 52, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center },
                    },
                });
            var flyout = new Flyout { Content = new ScrollViewer { Content = all, MaxHeight = 400 } };
            flyout.ShowAt(more!);
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            int count = Items?.Count ?? 0;
            if (count == 0)
                return default;
            int fits = double.IsInfinity(availableSize.Width)
                ? int.MaxValue
                : Math.Max(1, 1 + (int)((availableSize.Width - Size) / Step));
            int fitWithButton = double.IsInfinity(availableSize.Width) ? int.MaxValue : Math.Max(0, (int)((availableSize.Width - MoreWidth) / Step));
            shown = count <= Math.Min(fits, MaxCount) ? count : Math.Min(fitWithButton, MaxCount);
            if (more != null)
                more.Content = "+" + (count - shown);
            // really hidden, so the keyboard and screen readers skip them too
            for (int i = 0; i < Children.Count; i++)
            {
                Children[i].IsVisible = Children[i] == more ? shown < count : i < shown;
                Children[i].Measure(new Size(Children[i] == more ? MoreWidth : Size, Size));
            }
            return new Size(shown < count ? shown * Step + MoreWidth : Size + (shown - 1) * Step, Size);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double y = Math.Max(0, (finalSize.Height - Size) / 2);
            for (int i = 0; i < Children.Count; i++)
            {
                int place = Children[i] == more ? shown : i;
                Children[i].Arrange(new Rect(place * Step, y, Children[i] == more ? MoreWidth : Size, Size));
            }
            return finalSize;
        }
    }
}
