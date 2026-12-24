using Gambler.Bot.Strategies.Strategies.PresetListModels;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Gambler.Bot.Strategies.Helpers
{
    /// <summary>
    /// Bet lists as text files, one bet per line; blank lines are skipped. Reads DiceBot's lists.
    /// Every problem is a <see cref="FormatException"/> that says which line it is on.
    /// </summary>
    public static class BetListFile
    {
        // DiceBot's separators, and those of spreadsheets. A minus after an e belongs to a number like 1e-8.
        static readonly Regex Separator = new Regex(@"[/\\&;\t]|(?<![0-9][eE])-");

        /// <summary>Reads a Labouchere list: an amount per line.</summary>
        public static List<decimal> ParseAmounts(string text)
            => ParseLines(text, line => ParseAmount(line)).ToList();

        public static string FormatAmounts(IEnumerable<decimal> amounts)
            => string.Join(Environment.NewLine, amounts.Select(Format));

        /// <summary>
        /// Reads a preset list: an amount, then optionally and in any order a chance, "high" or "low",
        /// and "switch", separated by / \ &amp; - ; or tabs. For example: 0.001/49.5/high
        /// </summary>
        public static List<PresetDiceBet> ParsePresets(string text) => ParseLines(text, line =>
        {
            string[] parts = Separator.Split(line).Select(p => p.Trim()).ToArray();
            var bet = new PresetDiceBet { Amount = ParseAmount(parts[0]) };
            foreach (string part in parts.Skip(1).Where(p => p != ""))
            {
                switch (part.ToLowerInvariant())
                {
                    case "high": case "hi": bet.High = true; break;
                    case "low": case "lo": bet.High = false; break;
                    case "switch": bet.Switch = true; break;
                    default:
                        decimal chance = ParseNumber(part);
                        if (chance <= 0 || chance >= 100)
                            throw new FormatException($"\"{part}\" is not a chance between 0 and 100.");
                        bet.Chance = chance;
                        break;
                }
            }
            return bet;
        }).ToList();

        public static string FormatPresets(IEnumerable<PresetDiceBet> bets) => string.Join(Environment.NewLine, bets.Select(bet =>
        {
            var parts = new List<string> { Format(bet.Amount) };
            if (bet.Chance is decimal chance)
                parts.Add(Format(chance));
            if (bet.High is bool high)
                parts.Add(high ? "high" : "low");
            if (bet.Switch)
                parts.Add("switch");
            return string.Join("/", parts);
        }));

        static IEnumerable<T> ParseLines<T>(string text, Func<string, T> parse)
        {
            string[] lines = (text ?? "").Split('\n');
            bool any = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line == "")
                    continue;
                any = true;
                T bet;
                try
                {
                    bet = parse(line);
                }
                catch (FormatException e)
                {
                    throw new FormatException($"Line {i + 1}: {e.Message}", e);
                }
                yield return bet;
            }
            if (!any)
                throw new FormatException("The file has no bets in it.");
        }

        static decimal ParseAmount(string text)
        {
            decimal amount = ParseNumber(text);
            return amount >= 0 ? amount : throw new FormatException($"\"{text}\" is less than 0.");
        }

        // no thousands separators: 1,5 must never be read as 15
        static decimal ParseNumber(string text)
            => decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal value) ? value
                : decimal.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) ? value
                : throw new FormatException($"\"{text}\" is not a number.");

        static string Format(decimal value) => value.ToString("0.############################", CultureInfo.InvariantCulture);
    }
}
