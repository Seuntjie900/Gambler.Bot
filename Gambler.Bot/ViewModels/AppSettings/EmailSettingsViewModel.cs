using Gambler.Bot.Classes;
using Gambler.Bot.Emails;
using Gambler.Bot.Interfaces;
using Gambler.Bot.Notifications;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Gambler.Bot.ViewModels.AppSettings
{
    public class EmailSettingsViewModel : ViewModelBase
    {
        PersonalSettings settings;
        public PersonalSettings Settings { get=>settings; set { settings = value; Load(); }}
        public IEmailProvider Provider { get; set; }
        public List<string> Providers { get; set; }
        private string selectedProvider;
        public string SelectedProvider 
        { 
            get => selectedProvider; 
            set
            {
                selectedProvider = value;
                this.RaisePropertyChanged(nameof(SelectedProvider));
                this.RaisePropertyChanged(nameof(ShowSMTP));
            }
        }
        public bool ShowSMTP { get => SelectedProvider == "SMTP"; }
        public EmailSettingsViewModel(ILogger logger) : base(logger)
        {
            Providers = typeof(IEmailProvider).Assembly.GetTypes()
                .Where(type => type.IsClass && !type.IsAbstract && typeof(IEmailProvider).IsAssignableFrom(type)).Select(x => x.Name)
                .ToList(); 
    
        }
        private void Load()
        {
            if (Settings != null)
            {
                SelectedProvider = settings.EmailProviderType;
               
                if (SelectedProvider=="SMTP" )
                {
                    string sFile = Path.Combine(InstanceViewModel.SettingsDirectory, "SMTP.json");
                    if (File.Exists(sFile))
                    {
                        string ssettings = File.ReadAllText(sFile);
                        var settings = JsonSerializer.Deserialize<SMTPSettings>(ssettings);
                        this.smtpHost = settings.Host;
                        this.smtpPass = settings.Password;
                        this.smtpPort = settings.Port;
                        this.smtpUser = settings.Username;
                        this.Sender = settings.Sender;
                        this.Email = settings.Recipient;
                    }
                }
            }
        }
        public string smtpHost { get; set; }
        public int smtpPort { get; set; }
        public string smtpUser { get; set; }
        public string smtpPass { get; set; }
        public string Email { get; set; }
        public string Sender { get; set; }

        string testResult;
        /// <summary>How sending the test email went.</summary>
        public string TestResult { get => testResult; private set => this.RaiseAndSetIfChanged(ref testResult, value); }

        bool testing;
        public bool Testing { get => testing; private set => this.RaiseAndSetIfChanged(ref testing, value); }

        SMTPSettings EnteredSettings() => new SMTPSettings() { Host = smtpHost, Password = smtpPass, Port = smtpPort, Username = smtpUser, Sender = Sender, Recipient = Email };

        /// <summary>Sends a test email with what is entered now, saved or not.</summary>
        public async Task Test()
        {
            if (Testing)
                return;
            Testing = true;
            TestResult = null;
            try
            {
                var provider = new SMTP();
                provider.Apply(EnteredSettings());
                TestResult = await NotificationTest.Run(new EmailNotificationProvider(provider), TimeSpan.FromSeconds(30), _logger);
            }
            catch (Exception e)
            {
                // such as a port that does not exist
                TestResult = e.Message;
            }
            finally
            {
                Testing = false;
            }
        }

        public void Save()
        {
            settings.EmailProviderType = SelectedProvider;
            switch (selectedProvider)
            {
                case "SMTP": SMTPSettings tmp = EnteredSettings();
                    File.WriteAllText(Path.Combine(InstanceViewModel.SettingsDirectory, "SMTP.json"), JsonSerializer.Serialize(tmp));
                    break;
            }
        }
    }
}
