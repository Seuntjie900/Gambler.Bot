using Avalonia;
using Avalonia.Data;
using Avalonia.Data.Converters;
using System;
using System.Globalization;

namespace Gambler.Bot.Converters
{
    /// <summary>
    /// Shows an enum value in the current language, from the string resource "{parameter}.{value}".
    /// Without such a resource it shows the value's name.
    /// </summary>
    public class EnumToTextConverter : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value == null)
                return null;
            return Application.Current?.TryGetResource($"{parameter}.{value}", null, out object? text) == true ? text : value.ToString();
        }

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => BindingOperations.DoNothing;
    }
}
