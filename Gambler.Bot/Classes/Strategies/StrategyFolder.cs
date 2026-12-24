using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Gambler.Bot.Classes.Strategies
{
    /// <summary>A folder of saved bet settings to switch between quickly.</summary>
    public static class StrategyFolder
    {
        static readonly string[] Extensions = { ".json", ".betset" };

        /// <summary>The names of the settings files in the folder. Empty if there is no such folder.</summary>
        public static IReadOnlyList<string> Files(string? folder)
            => string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)
                ? Array.Empty<string>()
                : Directory.EnumerateFiles(folder)
                    .Where(f => Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
                    .Select(f => Path.GetFileName(f))
                    .OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
    }
}
