using Avalonia;
using Gambler.Bot.Classes;
using Gambler.Bot.Interfaces;
using Gambler.Bot.Notifications;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Gambler.Bot.ViewModels.AppSettings
{
    /// <summary>The settings page for the services in <see cref="NotificationServices.All"/>, and what to notify them of.</summary>
    public class NotificationServicesViewModel : ViewModelBase
    {
        readonly ISecretProtector protector = SecretProtector.Create(InstanceViewModel.SettingsDirectory);

        PersonalSettings settings;
        /// <summary>The settings being edited: a copy, until they are saved.</summary>
        public PersonalSettings Settings { get => settings; private set => this.RaiseAndSetIfChanged(ref settings, value); }

        IReadOnlyList<NotificationServiceViewModel> services = Array.Empty<NotificationServiceViewModel>();
        public IReadOnlyList<NotificationServiceViewModel> Services { get => services; private set => this.RaiseAndSetIfChanged(ref services, value); }

        public NotificationServicesViewModel(ILogger logger) : base(logger)
        {
        }

        public void Load(PersonalSettings personalSettings)
        {
            Settings = personalSettings;
            Services = NotificationServices.All
                .Select(type => new NotificationServiceViewModel(type, personalSettings.NotificationServices?.FirstOrDefault(s => s.Type == type.Id), protector, _logger))
                .ToList();
        }

        /// <summary>Why the settings cannot be saved, or null.</summary>
        public string? Verify() => Services.Select(s => s.Verify()).FirstOrDefault(problem => problem != null);

        public void Save()
        {
            // services this version does not know are kept
            var saved = (Settings.NotificationServices ?? new()).Where(s => NotificationServices.All.All(t => t.Id != s.Type)).ToList();
            saved.AddRange(Services.Select(s => s.ToSettings(protector)));
            Settings.NotificationServices = saved;
        }
    }

    public class NotificationServiceViewModel : ViewModelBase
    {
        // also for tests of settings that are not saved yet
        static readonly HttpClient Http = HttpNotificationProvider.CreateClient();
        readonly NotificationServiceType type;

        public NotificationServiceViewModel(NotificationServiceType type, NotificationServiceSettings? saved, ISecretProtector protector, ILogger logger) : base(logger)
        {
            this.type = type;
            Dictionary<string, string> values = NotificationServices.Read(type, saved, protector, out bool unreadable);
            Enabled = saved?.Enabled ?? false;
            Fields = type.Fields.Select(f => new NotificationFieldViewModel(f, values[f.Key])).ToList();
            if (unreadable)
                Result = Text("Unreadable");
        }

        public string Name => type.Name;
        public bool Enabled { get; set; }
        public IReadOnlyList<NotificationFieldViewModel> Fields { get; }

        string? result;
        /// <summary>How the test went, or what is wrong.</summary>
        public string? Result { get => result; private set => this.RaiseAndSetIfChanged(ref result, value); }

        bool testing;
        public bool Testing { get => testing; private set => this.RaiseAndSetIfChanged(ref testing, value); }

        INotificationProvider CreateProvider() => type.Create(Fields.ToDictionary(f => f.Key, f => f.Value ?? ""), Http);

        public string? Verify()
        {
            if (!Enabled)
                return null;
            try
            {
                CreateProvider();
                return null;
            }
            catch (ArgumentException e)
            {
                return e.Message;
            }
        }

        public NotificationServiceSettings ToSettings(ISecretProtector protector)
            => NotificationServices.Write(type, Enabled, Fields.ToDictionary(f => f.Key, f => f.Value ?? ""), protector);

        /// <summary>Sends a test with what is entered now, saved or not, and whether or not the service is enabled.</summary>
        public async Task Test()
        {
            if (Testing)
                return;
            Testing = true;
            Result = null;
            try
            {
                Result = await NotificationTest.Run(CreateProvider(), TimeSpan.FromSeconds(20), _logger);
            }
            catch (ArgumentException e)
            {
                Result = e.Message;
            }
            finally
            {
                Testing = false;
            }
        }

        internal static string Text(string key)
            => Application.Current?.TryGetResource("Localization.AppSettings.Notify." + key, null, out object? text) == true && text is string s ? s : key;
    }

    public class NotificationFieldViewModel
    {
        public NotificationFieldViewModel(NotificationField field, string value)
        {
            Key = field.Key;
            Label = NotificationServiceViewModel.Text(field.LabelKey);
            Mask = field.Secret ? '*' : '\0';
            Value = value;
        }

        public string Key { get; }
        public string Label { get; }
        /// <summary>Shown instead of the text of a secret.</summary>
        public char Mask { get; }
        public string? Value { get; set; }
    }

    static class NotificationTest
    {
        /// <summary>Sends a test notification. Returns how it went, for the user.</summary>
        public static async Task<string> Run(INotificationProvider provider, TimeSpan limit, ILogger logger)
        {
            using var timeout = new CancellationTokenSource(limit);
            try
            {
                await Task.Run(() => provider.SendAsync("Gambler.Bot", NotificationServiceViewModel.Text("TestMessage"), timeout.Token)).WaitAsync(timeout.Token);
                return NotificationServiceViewModel.Text("TestSent");
            }
            catch (OperationCanceledException)
            {
                return $"{provider.Name} did not answer in time.";
            }
            catch (Exception e)
            {
                Exception cause = e.GetBaseException();
                string problem = cause == e ? e.Message : $"{e.Message} {cause.Message}";
                logger?.LogWarning("{Provider} test failed: {Message}", provider.Name, problem);
                return problem;
            }
        }
    }
}
