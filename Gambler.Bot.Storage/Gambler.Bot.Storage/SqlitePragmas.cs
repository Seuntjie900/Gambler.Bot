using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Data.Common;

namespace Gambler.Bot.Storage
{
    /// <summary>
    /// SQLite settings that last only as long as a connection, applied to each one as it opens.
    /// Write-ahead logging itself is stored in the file (see <see cref="StorageSettings.Initialise"/>).
    /// </summary>
    sealed class SqlitePragmas : DbConnectionInterceptor
    {
        public static SqlitePragmas Instance { get; } = new();

        // NORMAL: with write-ahead logging the file stays consistent after a crash and commits skip a disk flush each.
        // busy_timeout: wait for another connection's write rather than fail at once.
        const string Pragmas = "PRAGMA synchronous=NORMAL; PRAGMA busy_timeout=5000;";

        public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) => Apply(connection);

        public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            Apply(connection);
            return Task.CompletedTask;
        }

        static void Apply(DbConnection connection)
        {
            using DbCommand command = connection.CreateCommand();
            command.CommandText = Pragmas;
            command.ExecuteNonQuery();
        }
    }
}
