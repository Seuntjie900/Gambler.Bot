using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Strategies.Helpers;
using System.Collections.Generic;
using System.Linq;

namespace Gambler.Bot.Classes
{
    /// <summary>What triggers can use, and how they read in the current language.</summary>
    public static class TriggerTexts
    {
        public static readonly IReadOnlyList<TriggerAction> BetActions = new[]
        {
            TriggerAction.Stop, TriggerAction.Reset, TriggerAction.Withdraw, TriggerAction.Tip,
            TriggerAction.Invest, TriggerAction.Bank, TriggerAction.ResetSeed, TriggerAction.Switch,
        };
        public static readonly IReadOnlyList<TriggerAction> NotificationActions = new[]
        {
            TriggerAction.Popup, TriggerAction.Email, TriggerAction.Alarm, TriggerAction.Chime, TriggerAction.Notify,
        };

        public static bool HasAmount(TriggerAction action) =>
            action is TriggerAction.Bank or TriggerAction.Invest or TriggerAction.Tip or TriggerAction.Withdraw;

        // emails go to the address in the email settings
        public static bool HasDestination(TriggerAction action) => action is TriggerAction.Tip or TriggerAction.Withdraw;

        /// <summary>Whether this is the name of a stat, such as SessionStats.Profit.</summary>
        public static bool IsStat(string? name) => name?.Split('.') is [var type, var property]
            && (type == nameof(SessionStats) ? typeof(SessionStats) : type == nameof(SiteStats) ? typeof(SiteStats) : null)?.GetProperty(property) != null;

        /// <summary>Whether everything the trigger needs is filled in. Betting stops with an error at one that isn't.</summary>
        public static bool IsComplete(Trigger trigger, bool notification)
        {
            if (!(notification ? NotificationActions : BetActions).Contains(trigger.Action) || !IsStat(trigger.TriggerProperty))
                return false;
            if (trigger.TargetType == CompareAgainst.Value ? !decimal.TryParse(trigger.Target, out _) : !IsStat(trigger.Target))
                return false;
            if (HasAmount(trigger.Action) && (trigger.ValueType != CompareAgainst.Property && trigger.ValueValue <= 0
                || trigger.ValueType != CompareAgainst.Value && !IsStat(trigger.ValueProperty)))
                return false;
            return !HasDestination(trigger.Action) || !string.IsNullOrWhiteSpace(trigger.Destination);
        }

        /// <summary>The trigger as a sentence: "When Profit is at least 5, stop betting".</summary>
        public static string Describe(Trigger trigger)
        {
            string target = decimal.TryParse(trigger.Target, out decimal number) ? Number(number) : Stat(trigger.Target);
            var action = Choice("Trigger.Action", trigger.Action);
            if (HasAmount(trigger.Action))
                action = Loc.Text("Trigger.Text.Amount", action, Amount(trigger.ValueType, trigger.ValueValue, trigger.ValueProperty, Number(trigger.ValueValue)));
            if (HasDestination(trigger.Action))
                action = Loc.Text("Trigger.Text.To", action, string.IsNullOrWhiteSpace(trigger.Destination) ? "…" : trigger.Destination);
            return Loc.Text("Trigger.Text", Stat(trigger.TriggerProperty), Choice("Trigger.Is", trigger.Comparison),
                Amount(trigger.TargetType, trigger.Percentage, trigger.Target, target), action);
        }

        static string Amount(CompareAgainst type, decimal percentage, string? stat, string value) => type switch
        {
            CompareAgainst.Percentage => Loc.Text("Trigger.Text.Percentage", Number(percentage), Stat(stat)),
            CompareAgainst.Property => Stat(stat),
            _ => value,
        };

        static string Number(decimal value) => value.ToString("0.########");
        static string Choice(string from, object value) => Loc.Find($"{from}.{value}") ?? value.ToString()!;
        static string Stat(string? name) => !IsStat(name) ? "…" : Loc.Find("Stat." + name) ?? name!;
    }
}
