#nullable enable
using System;

namespace Gambler.Bot.Strategies.ScriptEditing
{
    /// <summary>The languages of programmer mode.</summary>
    public enum ScriptLanguage { Lua, JavaScript, Python, CSharp }

    public static class ScriptLanguages
    {
        /// <summary>The language for a script file's extension, with or without the dot. Null if it is not one of ours.</summary>
        public static ScriptLanguage? FromExtension(string? extension) => extension?.TrimStart('.').ToLowerInvariant() switch
        {
            "lua" => ScriptLanguage.Lua,
            "js" => ScriptLanguage.JavaScript,
            "py" => ScriptLanguage.Python,
            "cs" => ScriptLanguage.CSharp,
            _ => null,
        };

        /// <summary>What turns the rest of a line into a comment.</summary>
        public static string LineComment(this ScriptLanguage language) => language switch
        {
            ScriptLanguage.Lua => "--",
            ScriptLanguage.Python => "#",
            ScriptLanguage.JavaScript or ScriptLanguage.CSharp => "//",
            _ => throw new ArgumentOutOfRangeException(nameof(language)),
        };
    }
}
