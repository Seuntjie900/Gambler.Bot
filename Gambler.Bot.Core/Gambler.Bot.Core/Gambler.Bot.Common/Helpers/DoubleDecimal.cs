using System.Globalization;

namespace Gambler.Bot.Common.Helpers
{
    /// <summary>
    /// Turns doubles into decimals the way .NET did before version 11: rounded to 15 significant digits, so
    /// 0.1 becomes 0.1. Since .NET 11 a cast keeps the double's exact binary value, and 0.1 becomes
    /// 0.1000000000000000055511151231. For bet amounts and chances that is a different bet, so do not cast those.
    /// </summary>
    public static class DoubleDecimal
    {
        public static decimal FromDouble(double value) => double.IsFinite(value)
            ? decimal.Parse(value.ToString("G15", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture)
            : (decimal)value; // throws, as it always did

        /// <summary>
        /// Repairs a decimal that something else cast from a double, such as the script engines when a script sets
        /// an amount. Any other decimal comes back unchanged: only a cast gives exactly a double's binary value.
        /// </summary>
        public static decimal Clean(decimal value)
        {
            if (decimal.IsInteger(value))
                return value;
            double source = (double)value;
            return (decimal)source == value ? FromDouble(source) : value;
        }
    }
}
