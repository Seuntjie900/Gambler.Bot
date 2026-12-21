using Avalonia.Interactivity;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Classes;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections.Generic;

namespace Gambler.Bot.ViewModels.AppSettings
{
    public class BetStorageViewModel: ViewModelBase
    {
        public List<string> Storages { get; set; }

        // Provider names as stored in PersonalSettings.Provider, in the same order as Storages.
        private static readonly string[] ProviderNames = { "SQLite", "MSSQL", "MySql", "MongoDB", "PostGres", "None" };

        private PersonalSettings settings;

        public PersonalSettings Settings
        {
            get { return settings; }
            set { settings = value; this.RaisePropertyChanged();
                Password = settings.EncryptConstring ? settings.EncrConnectionString : "";
                int index = Array.FindIndex(ProviderNames, x => string.Equals(x, settings.Provider, StringComparison.OrdinalIgnoreCase));
                SelectedStorageTypeIndex = index < 0 ? 0 : index;
            }
        }

        private string password;

        public string Password
        {
            get { return password; }
            set { password = value; }
        }
        private int selectedStorageTypeIndex = 0;

        public int SelectedStorageTypeIndex
        {
            get { return selectedStorageTypeIndex; }
            set { selectedStorageTypeIndex = value; this.RaisePropertyChanged(); SetStorageType(); }
        }

        private void SetStorageType()
        {
            switch (SelectedStorageTypeIndex)
            {
                case 0: DBVM = ViewModelFactory.Current.Create<SQLiteViewModel>() ; break;
                case 1: DBVM = ViewModelFactory.Current.Create<SQLServerViewModel>(); break;
                case 2: DBVM = ViewModelFactory.Current.Create<MySqlViewModel>(); break;
                case 3: DBVM = ViewModelFactory.Current.Create<MongoDBViewModel>(); break;
                case 4: DBVM = ViewModelFactory.Current.Create<PostGresViewModel>(); break;
                case 5: DBVM = null; break;
                default: DBVM = ViewModelFactory.Current.Create<SQLiteViewModel>(); break;
            }
        }

        private iDatabaseForm dbVM;

        public iDatabaseForm DBVM
        {
            get { return dbVM; }
            set { dbVM = value; this.RaisePropertyChanged(); }
        }


        public BetStorageViewModel(ILogger logger) : base(logger)
        {
            SelectedStorageTypeIndex = 0;
            Storages = new List<string>() { "SQLite", "SQL Server", "MySQL", "MongoDb", "PostGres", "None" };
        }

        /// <summary>
        /// Writes the selected storage into Settings when it differs from the saved one,
        /// so an unchanged provider keeps its existing connection string.
        /// </summary>
        public void ApplyChanges()
        {
            if (Settings == null)
                return;
            string selected = DBVM?.Provider() ?? "None";
            if (!string.Equals(selected, Settings.Provider, StringComparison.OrdinalIgnoreCase))
                UpdateSettings();
        }

        public void UpdateSettings()
        {
            Settings.Provider = DBVM?.Provider()??"None";
            Settings.EncryptConstring = !string.IsNullOrWhiteSpace(Password);
            Settings.SetConnectionString(DBVM?.ConnectionString(), Password);
        }

        public bool Verify()
        {
            return DBVM?.Validate()??true;
        }


    }
}
