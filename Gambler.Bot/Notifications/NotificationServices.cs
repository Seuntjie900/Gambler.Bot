using Gambler.Bot.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;

namespace Gambler.Bot.Notifications
{
    /// <summary>One service in the saved settings. Secret values are stored encrypted.</summary>
    public sealed class NotificationServiceSettings
    {
        /// <summary>The <see cref="NotificationServiceType.Id"/> it is for.</summary>
        public string Type { get; set; } = "";
        public bool Enabled { get; set; }
        public Dictionary<string, string> Values { get; set; } = new();
    }

    /// <summary>A setting of a service.</summary>
    /// <param name="LabelKey">The text on the settings page: a key under Localization.AppSettings.Notify.</param>
    /// <param name="Secret">Stored encrypted, and hidden on the settings page.</param>
    public sealed record NotificationField(string Key, string LabelKey, bool Secret = false, string Default = "");

    /// <summary>A kind of service: what the user has to fill in, and how to make a provider from that.</summary>
    /// <param name="Create">Throws an <see cref="ArgumentException"/>, with a message for the user, if the values will not do.</param>
    public sealed record NotificationServiceType(string Id, string Name, IReadOnlyList<NotificationField> Fields,
        Func<IReadOnlyDictionary<string, string>, HttpClient, INotificationProvider> Create);

    /// <summary>The services the bot can send notifications to.</summary>
    public static class NotificationServices
    {
        /// <summary>To offer another service, add it here. The settings page is built from this list.</summary>
        public static IReadOnlyList<NotificationServiceType> All { get; } = new[]
        {
            new NotificationServiceType("Webhook", "Webhook",
                new[] { new NotificationField("Address", "Address", Secret: true) },
                (values, http) => new WebhookNotificationProvider(http, values["Address"])),
            new NotificationServiceType("Discord", "Discord",
                new[] { new NotificationField("Address", "DiscordWebhook", Secret: true) },
                (values, http) => new DiscordNotificationProvider(http, values["Address"])),
            new NotificationServiceType("Telegram", "Telegram",
                new[] { new NotificationField("Token", "TelegramToken", Secret: true), new NotificationField("Chat", "TelegramChat") },
                (values, http) => new TelegramNotificationProvider(http, values["Token"], values["Chat"])),
            new NotificationServiceType("Ntfy", "ntfy",
                new[]
                {
                    new NotificationField("Server", "NtfyServer", Default: NtfyNotificationProvider.DefaultServer),
                    // anyone who knows the topic can read it
                    new NotificationField("Topic", "NtfyTopic", Secret: true),
                    new NotificationField("Token", "NtfyToken", Secret: true),
                },
                (values, http) => new NtfyNotificationProvider(http, values["Server"], values["Topic"], values["Token"])),
        };

        /// <summary>The values to fill in the settings page with, decrypted. <paramref name="unreadable"/> is true if a secret could not be.</summary>
        public static Dictionary<string, string> Read(NotificationServiceType type, NotificationServiceSettings? saved, ISecretProtector protector, out bool unreadable)
        {
            unreadable = false;
            var values = new Dictionary<string, string>();
            foreach (NotificationField field in type.Fields)
            {
                string? value = null;
                saved?.Values?.TryGetValue(field.Key, out value);
                if (field.Secret && !string.IsNullOrEmpty(value))
                {
                    value = protector.Unprotect(value);
                    unreadable |= value == null;
                }
                values[field.Key] = value ?? (saved == null ? field.Default : "");
            }
            return values;
        }

        /// <summary>The settings to save, with the secrets encrypted.</summary>
        public static NotificationServiceSettings Write(NotificationServiceType type, bool enabled, IReadOnlyDictionary<string, string> values, ISecretProtector protector)
        {
            var saved = new NotificationServiceSettings { Type = type.Id, Enabled = enabled };
            foreach (NotificationField field in type.Fields)
            {
                string value = values.TryGetValue(field.Key, out string? entered) ? entered?.Trim() ?? "" : "";
                saved.Values[field.Key] = field.Secret && value.Length > 0 ? protector.Protect(value) : value;
            }
            return saved;
        }

        /// <summary>Providers for the enabled services. One that cannot be used is left out and reported.</summary>
        public static IReadOnlyList<INotificationProvider> CreateEnabled(IEnumerable<NotificationServiceSettings>? settings, ISecretProtector protector, HttpClient http, Action<string> problem)
        {
            var providers = new List<INotificationProvider>();
            foreach (NotificationServiceSettings saved in settings ?? Enumerable.Empty<NotificationServiceSettings>())
            {
                // unknown: saved by a newer version of the bot
                if (saved?.Enabled != true || All.FirstOrDefault(t => t.Id == saved.Type) is not NotificationServiceType type)
                    continue;
                try
                {
                    Dictionary<string, string> values = Read(type, saved, protector, out bool unreadable);
                    if (unreadable)
                        problem($"{type.Name} notifications are off: the saved details cannot be read on this computer. Enter them again in the settings.");
                    else
                        providers.Add(type.Create(values, http));
                }
                catch (ArgumentException e)
                {
                    problem($"{type.Name} notifications are off: {e.Message}");
                }
            }
            return providers;
        }
    }
}
