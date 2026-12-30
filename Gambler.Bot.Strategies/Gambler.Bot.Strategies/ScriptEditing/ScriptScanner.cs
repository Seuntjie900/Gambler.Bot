#nullable enable
using System;

namespace Gambler.Bot.Strategies.ScriptEditing
{
    /// <summary>
    /// Reads a script up to a position to tell whether that position is in code, or in a string or
    /// comment. Code inside an interpolated string, such as $"{Win}", is code.
    /// </summary>
    ref struct ScriptScanner
    {
        readonly ReadOnlySpan<char> text;
        readonly ScriptLanguage language;
        int position;
        bool inCode;

        ScriptScanner(ReadOnlySpan<char> text, ScriptLanguage language)
        {
            this.text = text;
            this.language = language;
            inCode = true;
        }

        public static bool IsCode(string text, int offset, ScriptLanguage language)
        {
            var scanner = new ScriptScanner(text.AsSpan(0, Math.Clamp(offset, 0, text.Length)), language);
            scanner.Code(interpolated: false);
            return scanner.inCode;
        }

        readonly bool Done => position >= text.Length;
        readonly bool At(string value) => text[position..].StartsWith(value);
        bool Skip(string value)
        {
            if (!At(value))
                return false;
            position += value.Length;
            return true;
        }

        /// <summary>Reads code to the end, or to the brace that ends an interpolation.</summary>
        void Code(bool interpolated)
        {
            int depth = 0;
            inCode = true;
            while (!Done)
            {
                if (Comment() || String())
                    continue;
                char c = text[position++];
                if (!interpolated)
                    continue;
                if (c is '{' or '(' or '[')
                    depth++;
                else if (c is '}' or ')' or ']' && depth-- == 0)
                {
                    inCode = false;
                    return;
                }
            }
        }

        bool Comment()
        {
            switch (language)
            {
                case ScriptLanguage.Lua:
                    if (!Skip("--"))
                        return false;
                    if (LongBracket() is string close)
                        Until(close);
                    else
                        Until("\n");
                    return true;
                case ScriptLanguage.Python:
                    if (!Skip("#"))
                        return false;
                    Until("\n");
                    return true;
                default:
                    if (Skip("//"))
                        Until("\n");
                    else if (Skip("/*"))
                        Until("*/");
                    else
                        return false;
                    return true;
            }
        }

        /// <summary>Skips the start of a Lua [[ ]] or [=[ ]=] and returns its end, or null if there is none here.</summary>
        string? LongBracket()
        {
            if (Done || text[position] != '[')
                return null;
            int i = position + 1;
            while (i < text.Length && text[i] == '=')
                i++;
            if (i >= text.Length || text[i] != '[')
                return null;
            string close = "]" + new string('=', i - position - 1) + "]";
            position = i + 1;
            return close;
        }

        void Until(string close)
        {
            int found = text[position..].IndexOf(close);
            inCode = found >= 0;
            position = found < 0 ? text.Length : position + found + close.Length;
        }

        bool String()
        {
            if (language == ScriptLanguage.Lua && LongBracket() is string close)
            {
                Until(close);
                return true;
            }
            char quote = text[position];
            if (quote is not ('"' or '\'') && !(quote == '`' && language == ScriptLanguage.JavaScript))
                return false;

            bool interpolated = quote == '`', verbatim = false;
            for (int i = position - 1; i >= 0; i--)
            {
                char c = text[i];
                if (language == ScriptLanguage.CSharp && c is '$' or '@')
                {
                    interpolated |= c == '$';
                    verbatim |= c == '@';
                }
                else if (language == ScriptLanguage.Python && char.IsAsciiLetter(c))
                    interpolated |= c is 'f' or 'F';
                else
                    break;
            }

            string triple = new(quote, 3);
            bool isTriple = language is ScriptLanguage.Python or ScriptLanguage.CSharp && !verbatim && At(triple);
            string end = isTriple ? triple : quote.ToString();
            bool multiline = isTriple || verbatim || quote == '`';
            bool escapes = !verbatim && !(isTriple && language == ScriptLanguage.CSharp);
            position += end.Length;
            inCode = false;
            while (!Done)
            {
                if (verbatim && Skip("\"\"") || escapes && Skip("\\"))
                {
                    if (!verbatim && !Done)
                        position++;
                }
                else if (Skip(end))
                {
                    inCode = true;
                    return true;
                }
                else if (interpolated && language != ScriptLanguage.JavaScript && Skip("{{"))
                { }
                else if (interpolated && Skip(language == ScriptLanguage.JavaScript ? "${" : "{"))
                {
                    Code(interpolated: true);
                    if (Done)
                        return true;
                }
                else if (!multiline && text[position] == '\n')
                {
                    // not closed: the next line is most likely code again
                    inCode = true;
                    return true;
                }
                else
                    position++;
            }
            return true;
        }
    }
}
