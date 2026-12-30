#nullable enable
using System;
using System.Linq;

namespace Gambler.Bot.Strategies.ScriptEditing
{
    /// <summary>Turns lines into comments and back.</summary>
    public static class ScriptComments
    {
        /// <summary>
        /// Comments whole lines out, or in again if all of them already are comments. Empty lines are
        /// left alone.
        /// </summary>
        public static string Toggle(string lines, ScriptLanguage language)
        {
            string mark = language.LineComment();
            string[] all = lines.Split('\n');
            var used = all.Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
            if (used.Count == 0)
                return lines;
            bool remove = used.All(l => l.TrimStart().StartsWith(mark, StringComparison.Ordinal));
            // one column for all marks, so that the lines keep their shape
            int indent = used.Min(Indent);
            return string.Join('\n', all.Select(line =>
            {
                if (string.IsNullOrWhiteSpace(line))
                    return line;
                if (!remove)
                    return line.Insert(indent, mark + " ");
                int start = Indent(line), length = mark.Length;
                if (line.AsSpan(start + length).StartsWith(" "))
                    length++;
                return line.Remove(start, length);
            }));
        }

        static int Indent(string line) => line.Length - line.TrimStart().Length;
    }
}
