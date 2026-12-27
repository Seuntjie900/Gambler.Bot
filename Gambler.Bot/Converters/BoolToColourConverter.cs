using ActiproSoftware.UI.Avalonia.Themes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Styling;
using Gambler.Bot.Common.Games;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Gambler.Bot.Converters
{
    /// <summary>Colours the row of a bet by whether it won. Bind the theme variant too, so the colour follows it.</summary>
    public class BoolToColourConverter : IMultiValueConverter
    {
        public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
        {
            if (values.OfType<Bet>().FirstOrDefault() is { } bet)
            {
                string resource = bet.IsWin ? ThemeResourceKind.ControlBackgroundBrushSoftSuccess.ToResourceKey() : ThemeResourceKind.ControlBackgroundBrushSoftDanger.ToResourceKey();
                if (Application.Current.TryFindResource(resource,values.OfType<ThemeVariant>().FirstOrDefault() ?? App.Current.ActualThemeVariant, out object brush))
                {
                    return brush as IBrush;
                }
            }

            return Brushes.Transparent;
        }
    }
}
