using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;
using System.Data.Common;

namespace Gambler.Bot.Storage
{
    /// <summary>What the settings screen lets the user fill in. For SQLite only the database (its file) is used.</summary>
    public sealed record ConnectionFields(string Server = "", string Database = "", string Username = "", string Password = "");

    /// <summary>
    /// The connection settings of one database type while they are being edited: filled in from the
    /// saved connection string, and turned back into one. Options the form has no field for are kept,
    /// and a form nobody changed gives back exactly the string it was filled from.
    /// </summary>
    public sealed class ConnectionForm
    {
        readonly string? _saved;
        readonly ConnectionFields _original;

        /// <param name="provider">The database type.</param>
        /// <param name="saved">The connection string saved for this type, or null when it is a new choice.</param>
        /// <param name="defaults">What the form starts with when nothing is saved.</param>
        public ConnectionForm(StorageProvider provider, string? saved, ConnectionFields? defaults = null)
        {
            Provider = provider;
            _saved = string.IsNullOrWhiteSpace(saved) ? null : saved;
            _original = _saved == null ? defaults ?? new ConnectionFields() : Read(provider, _saved);
            Fields = _original;
        }

        public StorageProvider Provider { get; }
        public ConnectionFields Fields { get; set; }

        /// <summary>Whether the user changed anything.</summary>
        public bool Changed => Clean(Fields) != Clean(_original);

        /// <summary>What is wrong with the form, or null when it can be used. Does not connect.</summary>
        public string? Validate()
        {
            ConnectionFields fields = Clean(Fields);
            if (Provider == StorageProvider.Sqlite)
            {
                if (fields.Database.Length == 0)
                    return "Enter a database file.";
            }
            else
            {
                if (fields.Server.Length == 0)
                    return "Enter the database server.";
                if (fields.Database.Length == 0)
                    return "Enter the database name.";
                if (fields.Username.Length == 0 && !UsesWindowsLogin())
                    return "Enter the database username.";
            }
            try
            {
                ConnectionString();
                return null;
            }
            catch (Exception e) when (e is ArgumentException or FormatException or KeyNotFoundException)
            {
                return "These connection settings are not valid: " + e.Message;
            }
        }

        public string ConnectionString()
        {
            if (_saved != null && !Changed)
                return _saved;
            ConnectionFields fields = Clean(Fields);
            switch (Provider)
            {
                case StorageProvider.Sqlite:
                    return new SqliteConnectionStringBuilder(_saved ?? "") { DataSource = fields.Database }.ConnectionString;
                case StorageProvider.SqlServer:
                    var sqlServer = new SqlConnectionStringBuilder(_saved ?? "") { DataSource = fields.Server, InitialCatalog = fields.Database };
                    if (fields.Username.Length > 0)
                    {
                        sqlServer.Remove("Integrated Security");
                        sqlServer.UserID = fields.Username;
                        sqlServer.Password = fields.Password;
                    }
                    return sqlServer.ConnectionString;
                case StorageProvider.MySql:
                    var mySql = new MySqlConnectionStringBuilder(_saved ?? "") { Database = fields.Database, UserID = fields.Username, Password = fields.Password };
                    (mySql.Server, mySql.Port) = SplitPort(fields.Server) is (string myHost, int myPort) ? (myHost, (uint)myPort) : (fields.Server, 3306u);
                    return mySql.ConnectionString;
                case StorageProvider.PostgreSql:
                    var postgres = PostgresBuilder(_saved) ?? new NpgsqlConnectionStringBuilder();
                    postgres.Database = fields.Database;
                    postgres.Username = fields.Username;
                    postgres.Password = fields.Password;
                    (postgres.Host, postgres.Port) = SplitPort(fields.Server) ?? (fields.Server, NpgsqlConnection.DefaultPort);
                    return postgres.ConnectionString;
                default:
                    return "";
            }
        }

        bool UsesWindowsLogin()
        {
            if (Provider != StorageProvider.SqlServer || _saved == null)
                return false;
            try { return new SqlConnectionStringBuilder(_saved).IntegratedSecurity; }
            catch (Exception e) when (e is ArgumentException or FormatException) { return false; }
        }

        /// <summary>The fields in a connection string; blank ones when it cannot be read.</summary>
        static ConnectionFields Read(StorageProvider provider, string connection)
        {
            try
            {
                switch (provider)
                {
                    case StorageProvider.Sqlite:
                        return new ConnectionFields(Database: new SqliteConnectionStringBuilder(connection).DataSource);
                    case StorageProvider.SqlServer:
                        var sqlServer = new SqlConnectionStringBuilder(connection);
                        return new ConnectionFields(sqlServer.DataSource, sqlServer.InitialCatalog, sqlServer.UserID, sqlServer.Password);
                    case StorageProvider.MySql:
                        var mySql = new MySqlConnectionStringBuilder(connection);
                        return new ConnectionFields(mySql.Port == 3306 ? mySql.Server : $"{mySql.Server}:{mySql.Port}", mySql.Database, mySql.UserID, mySql.Password);
                    case StorageProvider.PostgreSql:
                        if (PostgresBuilder(connection) is NpgsqlConnectionStringBuilder postgres)
                            return new ConnectionFields(
                                postgres.Port == NpgsqlConnection.DefaultPort ? postgres.Host ?? "" : $"{postgres.Host}:{postgres.Port}",
                                postgres.Database ?? "", postgres.Username ?? "", postgres.Password ?? "");
                        // older versions wrote SQL Server's keywords, which Npgsql refuses
                        var old = new DbConnectionStringBuilder { ConnectionString = connection };
                        string Value(string key) => old.TryGetValue(key, out object? value) ? value?.ToString() ?? "" : "";
                        return new ConnectionFields(Value("Data Source"), Value("Initial Catalog"), Value("User Id"), Value("Password"));
                }
            }
            catch (Exception e) when (e is ArgumentException or FormatException or KeyNotFoundException)
            {
            }
            return new ConnectionFields();
        }

        static NpgsqlConnectionStringBuilder? PostgresBuilder(string? connection)
        {
            try { return new NpgsqlConnectionStringBuilder(connection ?? ""); }
            catch (Exception e) when (e is ArgumentException or FormatException or KeyNotFoundException) { return null; }
        }

        /// <summary>Host and port from "host:port"; null without a port (or for an IPv6 address).</summary>
        static (string Host, int Port)? SplitPort(string server)
        {
            string[] parts = server.Split(':');
            return parts.Length == 2 && int.TryParse(parts[1], out int port) && port is > 0 and <= 65535 ? (parts[0], port) : null;
        }

        static ConnectionFields Clean(ConnectionFields fields)
            => new((fields.Server ?? "").Trim(), (fields.Database ?? "").Trim(), (fields.Username ?? "").Trim(), fields.Password ?? "");
    }
}
