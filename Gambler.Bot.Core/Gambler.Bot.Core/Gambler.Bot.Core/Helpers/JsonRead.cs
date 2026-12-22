using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace Gambler.Bot.Core.Helpers
{
    /// <summary>
    /// Reads fields from site responses that may be missing, null, or a number written as text.
    /// </summary>
    internal static class JsonRead
    {
        /// <summary>The property, or null if it is missing or null.</summary>
        public static JsonElement? Get(this JsonElement json, string name)
            => json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value : null;

        public static decimal? GetNumber(this JsonElement json, string name) => json.Get(name) is JsonElement value ? AsNumber(value) : null;

        public static decimal? AsNumber(this JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetDecimal(out decimal number) => number,
            JsonValueKind.String when decimal.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out decimal number) => number,
            _ => null,
        };

        public static string GetText(this JsonElement json, string name) => json.Get(name) is JsonElement value
            ? value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString()
            : null;

        public static bool? GetBool(this JsonElement json, string name) => json.Get(name)?.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null,
        };

        /// <summary>The last item of an array property, or null if there is none.</summary>
        public static JsonElement? GetLast(this JsonElement json, string name)
            => json.Get(name) is JsonElement { ValueKind: JsonValueKind.Array } items && items.GetArrayLength() > 0 ? items.EnumerateArray().Last() : null;
    }
}
