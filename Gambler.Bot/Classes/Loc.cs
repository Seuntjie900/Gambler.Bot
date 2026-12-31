using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Gambler.Bot.Classes
{
    /// <summary>
    /// The texts of the current language, for code. Views use {DynamicResource Localization...} instead.
    /// Keeps its own copy of them, so any thread can read them: the bot's messages don't come from the UI thread.
    /// </summary>
    public static class Loc
    {
        const string Prefix = "Localization.";

        static volatile IReadOnlyDictionary<string, string> texts = new Dictionary<string, string>();
        // the messages of other libraries that have values in them, such as "Investing {0} {1}"
        static volatile IReadOnlyList<(Regex English, string Text)> messages = Array.Empty<(Regex, string)>();

        /// <summary>The current language, such as "en-US".</summary>
        internal static string Language { get; private set; } = "en-US";

        /// <summary>Reads the texts of the language the app starts with.</summary>
        internal static void Load(Application app)
        {
            if (LanguageOf(app) is { } language)
                Read(language);
        }

        /// <summary>Changes the language of the whole app. Everything on screen follows.</summary>
        internal static void Use(Application app, string language)
        {
            var uri = new Uri($"avares://Gambler.Bot/Assets/Lang/{language}.axaml");
            var added = new ResourceInclude(uri) { Source = uri };
            // first, so that whoever redraws because the resources change finds the new texts
            Read(added);
            Language = language;
            if (LanguageOf(app) is { } old)
                app.Resources.MergedDictionaries.Remove(old);
            app.Resources.MergedDictionaries.Add(added);
            // see App.axaml
            bool rightToLeft = new CultureInfo(language).TextInfo.IsRightToLeft;
            app.Resources["LanguageFlowDirection"] = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            app.Resources["LanguageValueAlignment"] = rightToLeft ? TextAlignment.Right : TextAlignment.Left;
            // the usual fonts have no slanted Arabic letters and would show boxes
            app.Resources["LanguagePlaceholderStyle"] = rightToLeft ? FontStyle.Normal : FontStyle.Italic;
        }

        // The language in App.axaml isn't a ResourceInclude here: the XAML compiler puts the texts themselves in its place
        static IResourceProvider? LanguageOf(Application app) => app.Resources.MergedDictionaries
            .FirstOrDefault(x => TextsOf(x)?.ContainsKey(Prefix + "Common.On") ?? false);

        static IResourceDictionary? TextsOf(IResourceProvider resources) =>
            resources as IResourceDictionary ?? (resources as ResourceInclude)?.Loaded;

        static void Read(IResourceProvider language)
        {
            var read = new Dictionary<string, string>();
            var dictionary = TextsOf(language)!;
            foreach (var key in dictionary.Keys.OfType<string>().ToList())
                if (dictionary.TryGetResource(key, null, out object? text) && text is string s)
                    read[key] = s.Replace("\\n", "\n");
            messages = Patterns(read);
            texts = read;
        }

        static List<(Regex, string)> Patterns(Dictionary<string, string> read)
        {
            const string message = Prefix + "Message.";
            return read.Where(x => x.Key.StartsWith(message) && x.Key.Contains("{0}"))
                // the most specific first
                .OrderByDescending(x => x.Key.Length)
                .Select(x => (new Regex("^" + Regex.Replace(Regex.Escape(x.Key.Substring(message.Length)), @"\\\{(\d)}", "(?<a$1>.+?)") + "$", RegexOptions.Singleline), x.Value))
                .ToList();
        }

        /// <summary>The text "Localization.{key}", or null if there is none.</summary>
        public static string? Find(string key) => texts.TryGetValue(Prefix + key, out string? text) ? text : null;

        /// <summary>The text "Localization.{key}" with the arguments filled in. Shows the key if there is no such text.</summary>
        public static string Text(string key, params object?[] args)
        {
            var text = Find(key) ?? key;
            return args.Length == 0 ? text : string.Format(text, args);
        }

        /// <summary>For English text from other libraries: its translation, or the text itself if there is none.</summary>
        public static string? Message(string? english)
        {
            if (english == null)
                return null;
            if (Find("Message." + english) is { } text)
                return text;
            foreach (var (pattern, translation) in messages)
                if (pattern.Match(english) is { Success: true } match)
                    return string.Format(translation, Enumerable.Range(0, match.Groups.Count - 1).Select(i => (object)match.Groups["a" + i].Value).ToArray());
            return english;
        }

        /// <summary>The name of a strategy as people read it. Settings and scripts keep the original.</summary>
        public static string? Strategy(string? name) => name == null ? null : Find("StrategyName." + name) ?? name;
    }
}
