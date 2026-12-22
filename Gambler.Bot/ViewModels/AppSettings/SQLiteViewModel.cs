using Avalonia.Interactivity;
using Gambler.Bot.Classes;
using Gambler.Bot.Storage;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Gambler.Bot.ViewModels.AppSettings
{
    public class SQLiteViewModel: ViewModelBase, iDatabaseForm
    {
        private ConnectionForm form;

        public string FileName
        {
            get { return form.Fields.Database; }
            set { form.Fields = form.Fields with { Database = value }; this.RaisePropertyChanged(); }
        }

        public SQLiteViewModel(ILogger logger):base(logger)
        {
            Load(null);
        }

        public void Load(string savedConnection)
        {
            form = new ConnectionForm(StorageProvider.Sqlite, savedConnection, new ConnectionFields(Database: PersonalSettings.DefaultSqlitePath()));
            this.RaisePropertyChanged(nameof(FileName));
        }

        public bool Changed => form.Changed;

        public string ConnectionString() => form.ConnectionString();

        public string Provider()
        {
            return "SQLite";
        }

        public string Validate() => form.Validate();

        private void SelectFile(object sender, RoutedEventArgs e)
        {
            /*SaveFileDialog dg = new SaveFileDialog();
            dg.Filter = "Sqlite Databases (*.db)|*.db";
            if (dg.ShowDialog() ?? false)
            {
                FileName = dg.FileName;
            }*/
            //TODO: Implement this
        }
    }
}
