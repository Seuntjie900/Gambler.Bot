using System.Linq;
using System.Text.RegularExpressions;

namespace Gambler.Bot.Classes.Charts
{
    /// <summary>Texts for ScottPlot, which draws them character by character unless it is told to shape them.</summary>
    public static class ChartText
    {
        // a word or number, with the sign before it and whatever holds it together, such as -1,234.5%
        static readonly Regex leftToRight = new(@"[-+]?[A-Za-z0-9]+(?:[.,:'-][A-Za-z0-9]+)*%?");

        /// <summary>
        /// Whether the letters of a text change with the ones beside them, as in Arabic and the scripts of India.
        /// Drawn one by one they end up loose or in the wrong order.
        /// </summary>
        public static bool NeedsShaping(string text) => text.Any(c => c is >= '\u0590' and < '\u1100');

        /// <summary>
        /// A text as ScottPlot has to get it when it shapes. It lays out a whole text in one direction,
        /// so in a right-to-left one the numbers would come out backwards: 100 as 001. This turns them round beforehand.
        /// </summary>
        public static string ForPlot(string text) => text.Any(IsRightToLeft)
            ? leftToRight.Replace(text, part => new string(part.Value.Reverse().ToArray()))
            : text;

        static bool IsRightToLeft(char c) => c is >= '\u0590' and < '\u0900' or >= '\uFB1D' and < '\uFE00' or >= '\uFE70' and < '\uFEFF';
    }
}
