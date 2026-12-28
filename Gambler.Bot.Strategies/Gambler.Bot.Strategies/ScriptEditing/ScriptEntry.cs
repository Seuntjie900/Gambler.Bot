#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace Gambler.Bot.Strategies.ScriptEditing
{
    public enum ScriptEntryKind
    {
        /// <summary>A variable the bot gives the script.</summary>
        Variable,
        /// <summary>A function the bot gives the script.</summary>
        Function,
        /// <summary>A function the script defines and the bot calls.</summary>
        Callback,
        /// <summary>A property of one of the bot's objects.</summary>
        Property,
    }

    /// <summary>The objects whose members the editor knows.</summary>
    public enum ScriptObject { Stats, SiteStats, SiteDetails, NextBet, PreviousBet, GameSettings, Error }

    /// <summary>A name scripts can use, as shown in completion and help.</summary>
    /// <param name="Name">Exactly as it must be written.</param>
    /// <param name="Section">The heading in ProgrammerMode.md that describes it, as the anchor in its link.</param>
    public sealed record ScriptEntry(string Name, ScriptEntryKind Kind, string Description, string Section)
    {
        /// <summary>What a function takes, by name.</summary>
        public IReadOnlyList<string> Parameters { get; init; } = [];

        /// <summary>The type of a property, such as "decimal". Empty for the rest.</summary>
        public string Type { get; init; } = "";

        /// <summary>The games that have the property, or none if every game does or it is not about games.</summary>
        public IReadOnlyList<string> Games { get; init; } = [];

        /// <summary>The object this is, if its members are known.</summary>
        public ScriptObject? Object { get; init; }

        /// <summary>Only there for scripts from version 3.</summary>
        public bool IsLegacy { get; init; }

        /// <summary>The name with its parameters or type, for the first line of the help.</summary>
        public string Signature => Kind switch
        {
            ScriptEntryKind.Function or ScriptEntryKind.Callback => $"{Name}({string.Join(", ", Parameters)})",
            _ when Type.Length > 0 => $"{Name}: {Type}",
            _ => Name,
        };

        /// <summary>The description, with the games it applies to.</summary>
        public string Help => Games.Any() ? $"{Description} ({string.Join(", ", Games)})" : Description;
    }
}
