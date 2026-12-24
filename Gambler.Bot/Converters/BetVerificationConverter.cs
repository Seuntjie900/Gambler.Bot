using Avalonia;
using Avalonia.Data.Converters;
using Gambler.Bot.Common.Games;
using Gambler.Bot.ViewModels.Common;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Gambler.Bot.Converters
{
    /// <summary>
    /// Shows whether a bet matches its seeds. Takes the bet and the <see cref="BetHistoryViewModel"/> that
    /// checks it; a third value, the view model's version, only makes the text refresh.
    /// </summary>
    public class BetVerificationConverter : IMultiValueConverter
    {
        static readonly EnumToTextConverter Text = new();

        public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
            => values.Count >= 2 && values[0] is Bet bet && values[1] is BetHistoryViewModel history
                ? Text.Convert(history.Verify(bet), targetType, "Localization.BetVerification", culture)
                : AvaloniaProperty.UnsetValue;
    }
}
