using System;

namespace Gambler.Bot.Classes
{
    /// <summary>The currency a script asks for with SetCurrency.</summary>
    public static class ScriptCurrency
    {
        /// <summary>True if the site has the currency, written exactly like that.</summary>
        public static bool IsOffered(string[]? siteCurrencies, string? currency)
            => siteCurrencies != null && Array.IndexOf(siteCurrencies, currency) >= 0;
    }
}
