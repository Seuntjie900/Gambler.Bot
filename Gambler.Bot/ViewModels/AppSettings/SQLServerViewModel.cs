using Gambler.Bot.Classes;
using Gambler.Bot.Storage;
using Microsoft.Extensions.Logging;
using ReactiveUI;

namespace Gambler.Bot.ViewModels.AppSettings
{
    public class SQLServerViewModel : ViewModelBase, iDatabaseForm
    {
        private ConnectionForm form;

        public SQLServerViewModel(ILogger logger) : base(logger)
        {
            Load(null);
        }

        public string DataSource
        {
            get { return form.Fields.Server; }
            set { form.Fields = form.Fields with { Server = value }; this.RaisePropertyChanged(); }
        }

        public string Database
        {
            get { return form.Fields.Database; }
            set { form.Fields = form.Fields with { Database = value }; this.RaisePropertyChanged(); }
        }

        public string Username
        {
            get { return form.Fields.Username; }
            set { form.Fields = form.Fields with { Username = value }; this.RaisePropertyChanged(); }
        }

        public string Pw
        {
            get { return form.Fields.Password; }
            set { form.Fields = form.Fields with { Password = value }; this.RaisePropertyChanged(); }
        }

        public void Load(string savedConnection)
        {
            form = new ConnectionForm(StorageSettings.ParseProvider(Provider()), savedConnection);
            this.RaisePropertyChanged(nameof(DataSource));
            this.RaisePropertyChanged(nameof(Database));
            this.RaisePropertyChanged(nameof(Username));
            this.RaisePropertyChanged(nameof(Pw));
        }

        public bool Changed => form.Changed;

        public string ConnectionString() => form.ConnectionString();

        public virtual string Provider() => "MSSQL";

        public string Validate() => form.Validate();
    }

    public class MySqlViewModel : SQLServerViewModel
    {
        public MySqlViewModel(ILogger logger) : base(logger)
        {
        }

        public override string Provider() => "MySql";
    }

    public class PostGresViewModel : SQLServerViewModel
    {
        public PostGresViewModel(ILogger logger) : base(logger)
        {
        }

        public override string Provider() => "PostGres";
    }
}
