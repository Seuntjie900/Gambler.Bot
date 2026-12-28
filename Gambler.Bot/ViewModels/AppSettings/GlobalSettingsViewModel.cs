using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Classes;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Helpers;
using Gambler.Bot.ViewModels.Common;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Reactive;
using System.Reactive.Linq;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Gambler.Bot.ViewModels.AppSettings
{
    public class GlobalSettingsViewModel : ViewModelBase
    {
        public Interaction<Unit?, Unit?> CloseWindow { get; internal set; }
        public event EventHandler SettingsSaved;
        public GeneralSettingsViewModel General { get; set; }
        public ErrorsViewModel Errors { get; set; }
        public BetStorageViewModel Storage { get; set; }
        public TriggersViewModel Triggers { get; set; }

        public EmailSettingsViewModel Emails { get; set; }

        public NotificationServicesViewModel Services { get; set; }

        private PersonalSettings _settings;
        public PersonalSettings Settings { get => _settings; }
        public bool Cancelled { get; set; } = false;

        private string error;

        /// <summary>Why the settings could not be saved, or null.</summary>
        public string Error
        {
            get => error;
            private set => this.RaiseAndSetIfChanged(ref error, value);
        }

        public void SetSettings(PersonalSettings settings, string storagePassword)
        {
            _settings = CopyHelper.CreateCopy(settings);
            General.Settings = _settings;
            Storage.Load(_settings, storagePassword);
            Emails.Settings = _settings;
            Services.Load(_settings);
            Triggers.SetTriggers(_settings?.Notifications);
            Errors.Clear();
            foreach (var error in _settings?.ErrorSettings)
            {
                Errors.AddItem(error);
            }
        }

        public GlobalSettingsViewModel(ILogger logger) : base(logger)
        {
            CloseWindow = new Interaction<Unit?, Unit?>();
            General = ViewModelFactory.Current.Create<GeneralSettingsViewModel>();
            Errors = ViewModelFactory.Current.Create<ErrorsViewModel>();
            Storage = ViewModelFactory.Current.Create<BetStorageViewModel>();
            Triggers = ViewModelFactory.Current.Create<TriggersViewModel>();
            Triggers.Notifications = true;
            Emails = ViewModelFactory.Current.Create<EmailSettingsViewModel>();
            Services = ViewModelFactory.Current.Create<NotificationServicesViewModel>();
        }

        public async Task Save()
        {
            Error = Storage.Verify() ?? Services.Verify();
            if (Error != null)
                return;
            Storage.ApplyChanges();
            Emails.Save();
            Services.Save();
            UISettings.Settings = General.UiSettings;
            SettingsSaved?.Invoke(this, new EventArgs());
            await CloseWindow.Handle(null);

        }

        public async Task Cancel()
        {
            //call close window interaction
            Cancelled = true;
            await CloseWindow.Handle(null);
        }
    }
}
