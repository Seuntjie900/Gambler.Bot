using Gambler.Bot.Classes;
using Gambler.Bot.Storage;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;

namespace Gambler.Bot.ViewModels.AppSettings
{
    public class BetStorageViewModel : ViewModelBase
    {
        // what the user can pick, in list order
        private static readonly (StorageProvider Provider, string Label)[] Types =
        {
            (StorageProvider.Sqlite, "SQLite"),
            (StorageProvider.SqlServer, "SQL Server"),
            (StorageProvider.MySql, "MariaDB / MySQL"),
            (StorageProvider.PostgreSql, "PostGres"),
            (StorageProvider.None, "None"),
        };

        // forms already opened, so that switching type and back keeps what was typed
        private readonly Dictionary<StorageProvider, iDatabaseForm> forms = new();

        private PersonalSettings settings;
        // the saved connection string, or null when there is none or it cannot be decrypted
        private string savedConnection;
        private string savedPassword = "";
        // the saved connection string is encrypted and its password is not known
        private bool locked;

        public List<string> Storages { get; } = Types.Select(t => t.Label).ToList();

        public BetStorageViewModel(ILogger logger) : base(logger)
        {
            SelectedStorageTypeIndex = 0;
        }

        /// <summary>Shows the saved settings.</summary>
        /// <param name="password">The password the connection string is encrypted with, or null if not known.</param>
        public void Load(PersonalSettings settings, string password)
        {
            this.settings = settings;
            savedConnection = null;
            locked = false;
            savedPassword = settings.EncryptConstring ? password ?? "" : "";
            if (!StorageSettings.IsSupported(settings.Provider))
                savedPassword = "";
            else
            {
                try
                {
                    locked = settings.EncryptConstring && savedPassword.Length == 0;
                    if (!locked)
                        savedConnection = settings.GetConnectionString(savedPassword);
                }
                catch (Exception e) when (e is CryptographicException or FormatException)
                {
                    locked = true;
                    savedPassword = "";
                }
            }
            Password = savedPassword;
            forms.Clear();
            SelectedStorageTypeIndex = Array.FindIndex(Types, t => t.Provider == StorageSettings.ParseProvider(settings.Provider));
        }

        private string password = "";

        public string Password
        {
            get { return password; }
            set { password = value ?? ""; this.RaisePropertyChanged(); }
        }

        /// <summary>The password of the settings as saved, or null when not encrypted or not known.</summary>
        public string SavedPassword => savedPassword.Length == 0 ? null : savedPassword;

        private int selectedStorageTypeIndex = 0;

        public int SelectedStorageTypeIndex
        {
            get { return selectedStorageTypeIndex; }
            set
            {
                if (value < 0 || value >= Types.Length)
                    return;
                selectedStorageTypeIndex = value;
                this.RaisePropertyChanged();
                DBVM = FormFor(Types[value].Provider);
            }
        }

        private iDatabaseForm FormFor(StorageProvider provider)
        {
            if (forms.TryGetValue(provider, out iDatabaseForm form))
                return form;
            form = provider switch
            {
                StorageProvider.Sqlite => ViewModelFactory.Current.Create<SQLiteViewModel>(),
                StorageProvider.SqlServer => ViewModelFactory.Current.Create<SQLServerViewModel>(),
                StorageProvider.MySql => ViewModelFactory.Current.Create<MySqlViewModel>(),
                StorageProvider.PostgreSql => ViewModelFactory.Current.Create<PostGresViewModel>(),
                _ => null,
            };
            if (form != null && settings != null && IsSaved(provider))
                form.Load(savedConnection);
            forms[provider] = form;
            return form;
        }

        private bool IsSaved(StorageProvider provider)
            => StorageSettings.IsSupported(settings.Provider) && StorageSettings.ParseProvider(settings.Provider) == provider;

        private iDatabaseForm dbVM;

        public iDatabaseForm DBVM
        {
            get { return dbVM; }
            set { dbVM = value; this.RaisePropertyChanged(); }
        }

        /// <summary>
        /// Whether saving would write new storage settings: another type, other fields, or another
        /// password. Otherwise the saved ones, which may have been edited by hand, are left alone.
        /// </summary>
        private bool Changed => settings != null
            && (!IsSaved(Types[SelectedStorageTypeIndex].Provider) || DBVM?.Changed == true || (DBVM != null && Password != savedPassword));

        /// <summary>What is wrong with the changes, or null when they can be saved.</summary>
        public string Verify()
        {
            if (!Changed || DBVM == null)
                return null;
            if (locked && IsSaved(Types[SelectedStorageTypeIndex].Provider) && !DBVM.Changed)
                return "The saved connection settings are encrypted. Enter them again to change the password.";
            return DBVM.Validate();
        }

        /// <summary>Writes the changes, if any, into the settings.</summary>
        public void ApplyChanges()
        {
            if (!Changed)
                return;
            string connection = DBVM?.ConnectionString();
            settings.Provider = DBVM?.Provider() ?? "None";
            settings.EncryptConstring = connection != null && !string.IsNullOrWhiteSpace(Password);
            settings.SetConnectionString(connection, Password);
            savedPassword = settings.EncryptConstring ? Password : "";
        }
    }
}
