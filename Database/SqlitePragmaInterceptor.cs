using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Data.Common;

namespace ODEliteTracker.Database
{
    public class SqlitePragmaInterceptor : DbConnectionInterceptor
    {
        private static readonly string PragmaSql = BuildPragmaSql();

        private static string BuildPragmaSql()
        {
            long totalRamGb = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024L * 1024 * 1024);

            // Scale page cache and memory-mapped I/O window to physical/VM RAM
            (int cacheSizeKb, long mmapBytes) = totalRamGb switch
            {
                <= 4 => (-32768, 268435456L),    // 32 MB cache, 256 MB mmap on 4 GB VMs/laptops
                <= 8 => (-64000, 536870912L),    // 64 MB cache, 512 MB mmap on 8 GB VMs/laptops
                _ => (-64000, 2147483648L)    // 64 MB cache, 2 GB mmap on 16+ GB desktops
            };

            return $"""
            PRAGMA journal_mode = WAL;
            PRAGMA synchronous = NORMAL;
            PRAGMA temp_store = MEMORY;
            PRAGMA cache_size = {cacheSizeKb};
            PRAGMA mmap_size = {mmapBytes};
            PRAGMA busy_timeout = 5000;
            """;
        }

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
