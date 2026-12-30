#nullable enable
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Handlers;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Strategies.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Gambler.Bot.Strategies.ScriptEditing
{
    /// <summary>
    /// Every name a programmer mode script can use, in one place, for the script editor.
    /// </summary>
    /// <remarks>
    /// The members of the bot's objects are read from their types, so only their descriptions are kept
    /// here. ScriptCatalogTests fails when a member has no description, when a description has no
    /// member, and when the variables and functions differ from what the scripts are given.
    /// </remarks>
    public static class ScriptCatalog
    {
        /// <summary>Where the guide the sections are in can be read.</summary>
        public const string GuideUrl = "https://github.com/Seuntjie900/Gambler.Bot/blob/master/ProgrammerMode.md";

        const string ByBot = "set-by-the-bot", ByScript = "set-by-you", Control = "controlling-the-bot", Money = "moving-money-and-changing-seeds",
            Messages = "messages-sounds-and-questions", Simulations = "simulations", HowItRuns = "how-a-script-runs",
            Errors = "handling-errors-with-onerror", Legacy = "scripts-from-version-3-legacy-lua";

        static readonly ScriptEntry[] common =
        [
            Variable("NextBet", "The bet to place next. Change its properties. In Reset() it is empty, so set all the properties for your game.", ByBot, ScriptObject.NextBet),
            Variable("PreviousBet", "The result of the last bet. Not available in Reset() on the first bet.", ByBot, ScriptObject.PreviousBet),
            Variable("Win", "True if the last bet won. Not meaningful in Reset().", ByBot),
            Variable("Balance", "Your balance in the current currency.", ByBot),
            Variable("Currency", "The current currency, such as btc. Empty in the simulator.", ByBot),
            Variable("Stats", "Statistics for this betting session.", ByBot, ScriptObject.Stats),
            Variable("SiteStats", "Your totals at the site.", ByBot, ScriptObject.SiteStats),
            Variable("SiteDetails", "What the site supports, and its game settings.", ByBot, ScriptObject.SiteDetails),
            Variable("InSimulation", "True when the script runs in the simulator.", ByBot),
            Variable("BetDelay", "Milliseconds to wait between the last bet and the next one, as a whole number. The simulator ignores it.", ByScript),
            Variable("MaintainBetDelay", "True keeps BetDelay for every bet. False (the default) uses it once and then sets it back to 0.", ByScript),

            Function("Stop", "Stops betting. The rest of your function still runs, so use return after it if needed.", Control),
            Function("ResetStats", "Starts a new session with empty statistics.", Control),
            Function("ChangeGame", "Switches to another game, such as \"Limbo\", and gives you a new NextBet with the same amount. Set its other properties after calling it.", Control, "game"),
            Function("SetCurrency", "Switches to another currency, written exactly as in SiteDetails.Currencies. Does nothing if the site does not have it.", Control, "currency"),
            Function("SetBotSpeed", "Turns the bot speed limit on or off and sets the maximum bets per second.", Control, "enabled", "betsPerSecond"),
            Function("Sleep", "Pauses the script. Use BetDelay to wait between bets, as the bot can stop while it is waiting for that.", Control, "milliseconds"),

            Function("Withdraw", "Withdraws real money to an address. Does nothing unless SiteDetails.canwithdraw is true.", Money, "address", "amount"),
            Function("Tip", "Tips another user with real money. Does nothing unless SiteDetails.cantip is true.", Money, "user", "amount"),
            Function("Bank", "Moves money to the site's bank or vault. Does nothing unless SiteDetails.canbank is true.", Money, "amount"),
            Function("Invest", "Invests real money in the site's bankroll. Does nothing unless SiteDetails.caninvest is true.", Money, "amount"),
            Function("ResetSeed", "Changes to a new seed. Does nothing unless SiteDetails.canresetseed is true.", Money),

            Function("Print", "Writes a line to the Console tab. Does nothing in the simulator.", Messages, "message"),
            Function("Alarm", "Plays the alarm sound. Does nothing in the simulator.", Messages),
            Function("Ching", "Plays the chime sound. Does nothing in the simulator.", Messages),
            Function("Read", "Asks you a question in a pop-up and returns the answer. Types: 0 yes or no, 1 whole number, 2 decimal number, 3 text, 4 hidden text.", Messages, "question", "type"),
            Function("Readadv", "Read with your own text on the buttons. inputText is not shown, so pass an empty string.", Messages, "question", "type", "inputText", "cancelText", "okText"),

            Function("RunSim", "Runs the current script in the simulator. Use true for saveLog if you want to export the bets. Not possible while the bot is betting.", Simulations, "balance", "bets", "saveLog"),
            Function("ExportSim", "Saves the bets of the last finished simulation started with saveLog as a CSV file.", Simulations, "fileName"),

            Callback("Reset", "You write this. Called for the first bet and whenever the bot resets the strategy. Fill in NextBet with your starting bet, and set your own variables back.", HowItRuns),
            Callback("CalculateBet", "You write this. Called after every bet. NextBet starts as a copy of the previous bet: change it into the bet to place next.", HowItRuns),
            Callback("OnError", "You can write this. Called when a bet or site action fails. Set Handled to true and choose an Action to decide what the bot does.", Errors, "error"),
        ];

        static readonly ScriptEntry[] legacy = Array.ConvertAll<ScriptEntry, ScriptEntry>(
        [
            Variable("nextbet", "The amount of the next bet, for dobet.", Legacy),
            Variable("chance", "The chance to win of the next bet in percent, for dobet.", Legacy),
            Variable("bethigh", "True to bet high and false to bet low, for dobet.", Legacy),
            Variable("currency", "The current currency. Change it in dobet to switch.", Legacy),
            Variable("game", "The name of the current game. Change it in dobet to switch.", Legacy),
            Variable("rangeType", "The type of a range dice bet: \"In\", \"Out\" or \"Double\". Set it every time dobet runs.", Legacy),
            Variable("min", "Where the range of a range dice bet starts, for dobet.", Legacy),
            Variable("max", "Where the range of a range dice bet ends, for dobet.", Legacy),
            Variable("min2", "Where the second range of a range dice bet starts, for dobet.", Legacy),
            Variable("max2", "Where the second range of a range dice bet ends, for dobet.", Legacy),
            Variable("win", "True if the last bet won. The same as Win.", Legacy),
            Variable("previousbet", "The amount of the last bet.", Legacy),
            Variable("lastBet", "The result of the last bet. The same as PreviousBet.", Legacy, ScriptObject.PreviousBet),
            Variable("currentprofit", "The profit of the last bet.", Legacy),
            Variable("balance", "Your balance. The same as Balance.", Legacy),
            Variable("profit", "The same as Stats.Profit.", Legacy),
            Variable("partialprofit", "The same as Stats.PartialProfit.", Legacy),
            Variable("currentstreak", "The current streak: positive for wins, negative for losses.", Legacy),
            Variable("bets", "The same as Stats.Bets.", Legacy),
            Variable("wins", "The same as Stats.Wins.", Legacy),
            Variable("losses", "The same as Stats.Losses.", Legacy),
            Variable("wagered", "The same as Stats.Wagered.", Legacy),
            Variable("site", "The same as SiteDetails.", Legacy, ScriptObject.SiteDetails),
            Variable("currencies", "The same as SiteDetails.Currencies.", Legacy),

            Function("withdraw", "The same as Withdraw.", Legacy, "address", "amount"),
            Function("invest", "The same as Invest.", Legacy, "amount"),
            Function("tip", "The same as Tip.", Legacy, "user", "amount"),
            Function("vault", "The same as Bank.", Legacy, "amount"),
            Function("stop", "The same as Stop.", Legacy),
            Function("resetseed", "The same as ResetSeed.", Legacy),
            Function("print", "The same as Print.", Legacy, "message"),
            Function("resetstats", "The same as ResetStats.", Legacy),
            Function("resetprofit", "Sets the session profit back to 0.", Legacy),
            Function("resetpartialprofit", "Sets the partial profit back to 0.", Legacy),
            Function("read", "The same as Read.", Legacy, "question", "type"),
            Function("readadv", "The same as Readadv.", Legacy, "question", "type", "inputText", "cancelText", "okText"),
            Function("alarm", "The same as Alarm.", Legacy),
            Function("ching", "The same as Ching.", Legacy),
            Function("exportsim", "The same as ExportSim.", Legacy, "fileName"),

            Callback("dobet", "The version 3 name for CalculateBet. Only used if there is no CalculateBet.", Legacy),
        ], e => e with { IsLegacy = true });

        // what the members of each object are; the names must be those of the type
        static readonly Dictionary<ScriptObject, (string Section, Dictionary<string, string> Descriptions)> descriptions = new()
        {
            [ScriptObject.Stats] = ("sessionstats", new()
            {
                ["Bets"] = "Number of bets in the session.",
                ["Wins"] = "Number of wins in the session.",
                ["Losses"] = "Number of losses in the session.",
                ["Wagered"] = "Total amount bet in the session.",
                ["Profit"] = "Profit for the session.",
                ["PartialProfit"] = "Profit since the partial profit was last reset.",
                ["TotalProfit"] = "Profit including what was cleared by resetprofit().",
                ["ProfitPerBet"] = "Average profit per bet.",
                ["ProfitPerHour"] = "Average profit per hour.",
                ["ProfitPer24Hour"] = "Average profit per 24 hours.",
                ["MaxProfit"] = "Highest profit reached.",
                ["MinProfit"] = "Lowest profit reached.",
                ["MaxProfitSinceReset"] = "Highest profit since the last reset.",
                ["MinProfitSinceReset"] = "Lowest profit since the last reset.",
                ["LargestBet"] = "Largest single bet.",
                ["LargestWin"] = "Largest single win.",
                ["LargestLoss"] = "Largest single loss.",
                ["ProfitSinceLastReset"] = "Profit since the last reset.",
                ["ProfitSinceSeedReset"] = "Profit since the seed was last reset for reaching a profit or loss. 0 while no such rule is on.",
                ["PorfitSinceLimitAction"] = "Profit since the last limit action. The name is misspelled in the bot.",
                ["Luck"] = "The average result of your bets as a percentage of what was to be expected: 100 is as expected, more is lucky.",
                ["HasLuck"] = "Whether Luck means anything yet: true once a bet with a known chance has been counted.",
                ["WinStreak"] = "Length of the current winning streak, or 0 while losing.",
                ["LossStreak"] = "Length of the current losing streak, or 0 while winning.",
                ["CurrentStreak"] = "The current streak as one number: positive for wins, negative for losses.",
                ["CurrentProfit"] = "Profit of the current streak.",
                ["StreakProfitSinceLastReset"] = "Profit of the current winning streak.",
                ["StreakLossSinceLastReset"] = "Loss of the current losing streak, as a negative number.",
                ["BestStreak"] = "The longest winning streak, including the current one.",
                ["BestStreak2"] = "The second longest winning streak, including the current one.",
                ["BestStreak3"] = "The third longest winning streak, including the current one.",
                ["WorstStreak"] = "The longest losing streak, including the current one.",
                ["WorstStreak2"] = "The second longest losing streak, including the current one.",
                ["WorstStreak3"] = "The third longest losing streak, including the current one.",
                ["AvgWin"] = "Average length of winning streaks.",
                ["AvgLoss"] = "Average length of losing streaks.",
                ["AvgStreak"] = "Average length of all streaks.",
                ["NumWinStreaks"] = "Number of winning streaks that have ended.",
                ["NumLossStreaks"] = "Number of losing streaks that have ended.",
                ["NumStreaks"] = "Number of streaks that have ended.",
                ["laststreakwin"] = "Used by the bot's own reset settings.",
                ["laststreaklose"] = "Used by the bot's own reset settings.",
                ["winsAtLastReset"] = "Used by the bot's own reset settings.",
                ["MissedOppositeHits"] = "How often the other side would have won in the current losing streak. Empty for games without two sides.",
                ["OppositeWins"] = "How often the other side would have won in total. Empty for games without two sides.",
                ["StartTime"] = "When betting last started.",
                ["EndTime"] = "When betting last stopped.",
                ["RunningTime"] = "Milliseconds spent betting, not counting the current run.",
                ["BettingSpeed"] = "Recent bets per second.",
                ["AvgBettingSpeed"] = "Average bets per second.",
                ["Simulation"] = "True for a simulation.",
            }),
            [ScriptObject.SiteStats] = ("sitestats", new()
            {
                ["Balance"] = "Your balance.",
                ["Bets"] = "Your number of bets at the site.",
                ["Wins"] = "Your number of wins at the site.",
                ["Losses"] = "Your number of losses at the site.",
                ["Wagered"] = "Total amount bet at the site.",
                ["Profit"] = "Your profit at the site.",
            }),
            [ScriptObject.SiteDetails] = ("sitedetails", new()
            {
                ["Name"] = "Name of the site.",
                ["siteurl"] = "Address of the site.",
                ["edge"] = "House edge in percent. Use the edge in GameSettings for a specific game.",
                ["maxroll"] = "Highest dice roll.",
                ["Currencies"] = "Currencies you can use.",
                ["Games"] = "Games the bot supports at this site.",
                ["GameSettings"] = "Settings for each game, by game name, such as GameSettings[\"Dice\"].",
                ["canwithdraw"] = "True if Withdraw works at this site.",
                ["cantip"] = "True if Tip works at this site.",
                ["canbank"] = "True if Bank works at this site.",
                ["caninvest"] = "True if Invest works at this site.",
                ["canresetseed"] = "True if ResetSeed works at this site.",
                ["tipusingname"] = "True if you tip by user name.",
                ["NonceBased"] = "True if the site uses one seed for many bets.",
            }),
            [ScriptObject.NextBet] = ("setting-up-the-bet", new()
            {
                ["Amount"] = "The bet size in the current currency.",
                ["Chance"] = "The chance to win in percent. Use 49.5 for 49.5%.",
                ["High"] = "True to bet high and false to bet low.",
                ["Payout"] = "The multiplier to play for. Use 2 for 2x.",
                ["Type"] = "Whether to bet inside the range (0, In), outside it (1, Out) or inside either of two ranges (2, Double).",
                ["Min"] = "Where the range starts.",
                ["Max"] = "Where the range ends.",
                ["Min2"] = "Where the second range starts, for the type Double.",
                ["Max2"] = "Where the second range ends, for the type Double.",
            }),
            [ScriptObject.PreviousBet] = ("bet-results", new()
            {
                ["Game"] = "The game that was played.",
                ["TotalAmount"] = "Amount that was bet.",
                ["Profit"] = "Profit of the bet, negative for a loss.",
                ["IsWin"] = "True if the bet won.",
                ["BetID"] = "The site's ID for the bet.",
                ["DateValue"] = "When the bet was placed.",
                ["Currency"] = "Currency of the bet.",
                ["Edge"] = "House edge in percent.",
                ["Site"] = "Name of the site.",
                ["Userid"] = "Your user ID at the site.",
                ["Guid"] = "The bot's own ID for the bet.",
                ["Roll"] = "The number that was rolled.",
                ["High"] = "True if the bet was high, false if it was low.",
                ["Chance"] = "The chance to win in percent.",
                ["Payout"] = "The multiplier you chose.",
                ["Result"] = "Limbo: the multiplier that came up. HiLo: the card drawn, 1 (ace) to 13 (king).",
                ["Crash"] = "Where the round crashed.",
                ["Card"] = "The card guessed from, 1 (ace) to 13 (king).",
                ["CardName"] = "The card guessed from, as text.",
                ["ResultName"] = "The card drawn, as text.",
                ["Type"] = "Whether the bet was inside the range, outside it or inside either of two ranges.",
                ["Min"] = "Where the range starts.",
                ["Max"] = "Where the range ends.",
                ["Min2"] = "Where the second range starts.",
                ["Max2"] = "Where the second range ends.",
                ["Nonce"] = "The number of the bet with this seed. Not every site gives it.",
                ["ServerHash"] = "Hash of the server seed. Not every site gives it.",
                ["ServerSeed"] = "The server seed, normally only known after the seed has changed.",
                ["ClientSeed"] = "The client seed. Not every site gives it.",
            }),
            [ScriptObject.GameSettings] = ("game-settings", new()
            {
                ["Edge"] = "House edge in percent.",
                ["MaxRoll"] = "Highest roll.",
                ["MaxPayout"] = "Highest payout you can choose.",
                ["IsMultiplayer"] = "True if all players share a round.",
                ["EqualLoses"] = "True if drawing the same rank loses, false if it wins.",
                ["SupportsDouble"] = "True if you can bet on two ranges.",
            }),
            [ScriptObject.Error] = (Errors, new()
            {
                ["Type"] = "The kind of error, such as BetTooLow. A number in JavaScript.",
                ["Message"] = "The message from the site or the bot.",
                ["Handled"] = "Set this to true if your script has decided what to do.",
                ["Action"] = "What the bot must do: Retry, Resume, Reset, ResumeAsWin, ResumeAsLoss or Stop. Only used when Handled is true.",
            }),
        };

        /// <summary>Members scripts can reach but have no use for. They are not offered.</summary>
        static readonly Dictionary<ScriptObject, string[]> unlisted = new()
        {
            [ScriptObject.Stats] = ["SessionStatsId", "RunningTimeSpan", "IsRunning", "Streaks"],
            [ScriptObject.SiteStats] = ["Currency", "Game"],
            [ScriptObject.SiteDetails] = ["name"],
            [ScriptObject.NextBet] = ["GUID", "Game", "BetDelay", "WinningRanks"],
            [ScriptObject.PreviousBet] = ["Date", "Amount", "WinnableType", "Range"],
            [ScriptObject.GameSettings] = [],
            [ScriptObject.Error] = ["Fatal"],
        };

        static readonly Dictionary<ScriptObject, ScriptEntry[]> members =
            Enum.GetValues<ScriptObject>().ToDictionary(o => o, ReadMembers);

        /// <summary>The variables and functions of a language.</summary>
        public static IReadOnlyList<ScriptEntry> Globals(ScriptLanguage language) => language == ScriptLanguage.Lua ? lua : common;
        static readonly ScriptEntry[] lua = [.. common, .. legacy];

        /// <summary>The properties of one of the bot's objects.</summary>
        public static IReadOnlyList<ScriptEntry> Members(ScriptObject scriptObject) => members[scriptObject];

        /// <summary>Descriptions for members the type does not have, and members without a description.</summary>
        public static IEnumerable<string> Drift()
        {
            foreach (var (scriptObject, (_, described)) in descriptions)
            {
                var real = Properties(scriptObject).Select(p => p.Property.Name).ToHashSet();
                string[] hidden = unlisted[scriptObject];
                foreach (string name in described.Keys.Concat(hidden).Where(n => !real.Contains(n)))
                    yield return $"{scriptObject}.{name} is in ScriptCatalog but not in the type";
                foreach (string name in real.Where(n => !described.ContainsKey(n) && !hidden.Contains(n)))
                    yield return $"{scriptObject}.{name} is in the type but not in ScriptCatalog: describe it or list it as unlisted";
            }
        }

        static ScriptEntry[] ReadMembers(ScriptObject scriptObject)
        {
            var (section, described) = descriptions[scriptObject];
            var properties = Properties(scriptObject).ToList();
            int games = properties.Select(p => p.Game).Distinct().Count();
            return properties
                .Where(p => !unlisted[scriptObject].Contains(p.Property.Name))
                .GroupBy(p => p.Property.Name)
                .Select(same =>
                {
                    var of = same.Select(p => p.Game).OfType<string>().Distinct().ToList();
                    return new ScriptEntry(same.Key, ScriptEntryKind.Property, described.GetValueOrDefault(same.Key, ""), section)
                    {
                        Type = string.Join(" or ", same.Select(p => TypeName(p.Property.PropertyType)).Distinct()),
                        Games = of.Count < games ? of : [],
                        Object = scriptObject == ScriptObject.SiteDetails && same.Key == nameof(SiteDetails.GameSettings) ? ScriptObject.GameSettings : null,
                    };
                })
                .ToArray();
        }

        static IEnumerable<(PropertyInfo Property, string? Game)> Properties(ScriptObject scriptObject) => scriptObject switch
        {
            ScriptObject.Stats => Of(typeof(SessionStats)),
            ScriptObject.SiteStats => Of(typeof(SiteStats)),
            ScriptObject.SiteDetails => Of(typeof(SiteDetails)),
            ScriptObject.Error => Of(typeof(BotErrorEventArgs)),
            ScriptObject.NextBet => PerGame(typeof(PlaceBet)),
            ScriptObject.PreviousBet => PerGame(typeof(Bet)),
            ScriptObject.GameSettings => PerGame(typeof(IGameConfig)),
            _ => throw new ArgumentOutOfRangeException(nameof(scriptObject)),
        };

        static IEnumerable<(PropertyInfo Property, string? Game)> Of(Type type, string? game = null)
            => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
                .Select(p => (p, game));

        // a game keeps its bet, result and settings in a namespace of its own
        static IEnumerable<(PropertyInfo Property, string? Game)> PerGame(Type baseType)
            => from handler in GameHandlers.All
               let bet = handler.CreateEmpty()
               where bet != null
               from type in baseType.Assembly.GetExportedTypes()
               where type.IsClass && !type.IsAbstract && type.Namespace == bet.GetType().Namespace && baseType.IsAssignableFrom(type)
               from property in Of(type, handler.Game.ToString())
               select property;

        static string TypeName(Type type)
        {
            if (Nullable.GetUnderlyingType(type) is Type underlying)
                return TypeName(underlying) + "?";
            if (type.IsArray)
                return "list of " + TypeName(type.GetElementType()!);
            if (type.IsEnum)
                return type.Name;
            if (type.IsGenericType)
                return "dictionary";
            return Type.GetTypeCode(type) switch
            {
                TypeCode.Decimal => "decimal",
                TypeCode.Int32 => "int",
                TypeCode.Int64 => "long",
                TypeCode.Boolean => "bool",
                TypeCode.String => "string",
                _ => type.Name,
            };
        }

        static ScriptEntry Variable(string name, string description, string section, ScriptObject? scriptObject = null)
            => new(name, ScriptEntryKind.Variable, description, section) { Object = scriptObject };

        static ScriptEntry Function(string name, string description, string section, params string[] parameters)
            => new(name, ScriptEntryKind.Function, description, section) { Parameters = parameters };

        static ScriptEntry Callback(string name, string description, string section, params string[] parameters)
            => new(name, ScriptEntryKind.Callback, description, section) { Parameters = parameters };
    }
}
