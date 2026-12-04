using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Data.Common;

namespace ODEliteTracker.Database
{
    public class SqlitePragmaInterceptor : DbConnectionInterceptor
    {
        private const string PragmaSql = """
        PRAGMA journal_mode = WAL;
        PRAGMA synchronous = NORMAL;
        PRAGMA temp_store = MEMORY;
        PRAGMA cache_size = -64000;
        PRAGMA mmap_size = 2147483648;
        PRAGMA busy_timeout = 5000;
        """;

        public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
        {
            using var cmd = connection.CreateCommand();
            cmd.CommandText = PragmaSql;
            cmd.ExecuteNonQuery();
        }

        public override async Task ConnectionOpenedAsync(
            DbConnection connection,
            ConnectionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = PragmaSql;
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
