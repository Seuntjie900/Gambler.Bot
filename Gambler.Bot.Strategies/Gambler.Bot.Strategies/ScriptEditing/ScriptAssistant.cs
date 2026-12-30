#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Gambler.Bot.Strategies.ScriptEditing
{
    /// <summary>What can be written at a position in a script.</summary>
    /// <param name="Start">Where the word being written starts.</param>
    /// <param name="End">Where it ends, which can be after the caret.</param>
    /// <param name="Word">The part of the word before the caret.</param>
    public sealed record ScriptCompletion(int Start, int End, string Word, IReadOnlyList<ScriptEntry> Entries)
    {
        /// <summary>
        /// Whether accepting the entry would change nothing, so that Enter should start a new line instead.
        /// </summary>
        public bool IsComplete(ScriptEntry entry) => entry.Name == Word && End == Start + Word.Length && entry.Kind != ScriptEntryKind.Function;
    }

    /// <summary>Finds completions and help for a position in a script, from <see cref="ScriptCatalog"/>.</summary>
    public static partial class ScriptAssistant
    {
        // typing one of these must not bring up a list that Enter would then accept from
        static readonly Dictionary<ScriptLanguage, HashSet<string>> keywords = new()
        {
            [ScriptLanguage.Lua] = Words("and break do else elseif end false for function goto if in local nil not or repeat return then true until while"),
            [ScriptLanguage.JavaScript] = Words("break case catch class const continue default delete do else false finally for function if in instanceof let new null of return switch this throw true try typeof var void while"),
            [ScriptLanguage.Python] = Words("and as assert break class continue def del elif else except False finally for from global if import in is lambda None nonlocal not or pass raise return True try while with yield"),
            [ScriptLanguage.CSharp] = Words("as bool break case catch class const continue decimal default do double dynamic else false finally for foreach if in int is long new null object out return string switch this throw true try using var void while"),
        };

        static HashSet<string> Words(string words) => words.Split(' ').ToHashSet();

        /// <summary>
        /// The names that fit at the caret, best first, or null if there are none.
        /// </summary>
        /// <param name="asked">
        /// True if the user asked for the list. Otherwise it is stricter, to stay out of the way of typing.
        /// </param>
        public static ScriptCompletion? Complete(string text, int caret, ScriptLanguage language, bool asked)
        {
            if (caret < 0 || caret > text.Length || !ScriptScanner.IsCode(text, caret, language))
                return null;
            var (start, end) = WordAt(text, caret);
            string word = text[start..caret];
            if (word.Length > 0 && char.IsAsciiDigit(word[0]))
                return null;

            IEnumerable<ScriptEntry> entries;
            if (MemberDot(text, start) is int dot)
            {
                if (OwnerAt(text, dot, language) is not ScriptObject owner)
                    return null;
                entries = ScriptCatalog.Members(owner);
            }
            else
            {
                if (!asked && (word.Length == 0 || keywords[language].Contains(word)))
                    return null;
                entries = ScriptCatalog.Globals(language);
                switch (PreviousWord(text, start))
                {
                    // naming a function: only those the bot calls make sense
                    case "function" or "def" or "void":
                        entries = entries.Where(e => e.Kind == ScriptEntryKind.Callback);
                        break;
                    case "local" or "var" or "let" or "const" or "decimal" or "int" or "bool" or "string" or "double" or "long" or "dynamic" when !asked:
                        return null;
                }
            }

            var ranked = entries
                .Select(e => (Entry: e, Rank: Rank(e.Name, word)))
                .Where(e => e.Rank < (asked ? 4 : 3))
                .OrderBy(e => e.Rank)
                .ThenBy(e => e.Entry.IsLegacy)
                .ThenBy(e => e.Entry.Name, StringComparer.OrdinalIgnoreCase)
                .Select(e => e.Entry)
                .ToList();
            return ranked.Count == 0 ? null : new ScriptCompletion(start, end, word, ranked);
        }

        static int Rank(string name, string word)
            => name == word ? 0
            : name.StartsWith(word, StringComparison.Ordinal) ? 1
            : name.StartsWith(word, StringComparison.OrdinalIgnoreCase) ? 2
            : name.Contains(word, StringComparison.OrdinalIgnoreCase) ? 3
            : 4;

        /// <summary>The word at the caret, or an empty string.</summary>
        public static string Word(string text, int caret)
        {
            var (start, end) = WordAt(text, Math.Clamp(caret, 0, text.Length));
            return text[start..end];
        }

        /// <summary>The entry for the word at the caret, or null if it is not one the bot provides.</summary>
        public static ScriptEntry? Help(string text, int caret, ScriptLanguage language)
        {
            var (start, end) = WordAt(text, Math.Clamp(caret, 0, text.Length));
            return start == end ? null : Resolve(text, end, language);
        }

        /// <summary>The entry for the name or chain of names, such as Stats.Profit, that ends at a position.</summary>
        static ScriptEntry? Resolve(string text, int end, ScriptLanguage language)
        {
            // the settings of one game: SiteDetails.GameSettings["Dice"]
            if (end > 0 && text[end - 1] == ']')
            {
                int open = text.LastIndexOf('[', end - 1);
                return open > 0 && Resolve(text, open, language) is { Object: ScriptObject.GameSettings } settings ? settings : null;
            }

            int start = end;
            while (start > 0 && IsWordCharacter(text[start - 1]))
                start--;
            string name = text[start..end];
            if (name.Length == 0)
                return null;
            if (MemberDot(text, start) is int dot)
            {
                return OwnerAt(text, dot, language) is ScriptObject owner ? ScriptCatalog.Members(owner).FirstOrDefault(e => e.Name == name) : null;
            }
            if (OnErrorParameter().Matches(text).Any(m => m.Groups[1].Value == name))
                return new ScriptEntry(name, ScriptEntryKind.Variable, "What went wrong, and what to do about it.", "handling-errors-with-onerror") { Object = ScriptObject.Error };
            return ScriptCatalog.Globals(language).FirstOrDefault(e => e.Name == name);
        }

        /// <summary>The object before a dot, if its members are known.</summary>
        static ScriptObject? OwnerAt(string text, int dot, ScriptLanguage language)
        {
            var owner = Resolve(text, dot, language)?.Object;
            // the dictionary itself has no members to offer, only the settings in it
            return owner == ScriptObject.GameSettings && text[dot - 1] != ']' ? null : owner;
        }

        [GeneratedRegex(@"\bOnError\s*\(\s*(?:[\w.]+\s+)?(\w+)\s*\)")]
        private static partial Regex OnErrorParameter();

        /// <summary>
        /// Where the owner of the member that starts here ends, or null if it is not a member. Two dots
        /// are Lua's way to join text, and the end of JavaScript's three.
        /// </summary>
        static int? MemberDot(string text, int start)
        {
            if (start < 2 || text[start - 1] != '.' || text[start - 2] == '.')
                return null;
            int end = start - 1;
            return text[end - 1] == '?' ? end - 1 : end;
        }

        static string PreviousWord(string text, int start)
        {
            int end = start;
            while (end > 0 && text[end - 1] is ' ' or '\t')
                end--;
            return end == start ? "" : text[WordAt(text, end).Start..end];
        }

        static (int Start, int End) WordAt(string text, int caret)
        {
            int start = caret, end = caret;
            while (start > 0 && IsWordCharacter(text[start - 1]))
                start--;
            while (end < text.Length && IsWordCharacter(text[end]))
                end++;
            return (start, end);
        }

        static bool IsWordCharacter(char c) => char.IsLetterOrDigit(c) || c == '_';
    }
}
