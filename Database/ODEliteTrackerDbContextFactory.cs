using Microsoft.EntityFrameworkCore;
using System.IO;

namespace ODEliteTracker.Database
{
    public sealed class ODEliteTrackerDbContextFactory : IDbContextFactory<ODEliteTrackerDbContext>
    {
        private static readonly SqlitePragmaInterceptor _pragmaInterceptor = new();
        private readonly DbContextOptions<ODEliteTrackerDbContext> _options;

        public ODEliteTrackerDbContextFactory(string connectionString)
        {
            EnsureIncrementalAutoVacuumOnNewDb(connectionString);

            _options = new DbContextOptionsBuilder<ODEliteTrackerDbContext>()
                .UseSqlite(connectionString, x => x.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
                .AddInterceptors(_pragmaInterceptor)
                .Options;
        }

        public ODEliteTrackerDbContext CreateDbContext() => new(_options);

        private static void EnsureIncrementalAutoVacuumOnNewDb(string connectionString)
        {
            using var conn = new Microsoft.Data.Sqlite.SqliteConnection(connectionString);
            conn.Open();

            using var checkCmd = conn.CreateCommand();
            checkCmd.CommandText = "SELECT page_count FROM pragma_page_count();";
            long pageCount = Convert.ToInt64(checkCmd.ExecuteScalar());

            // Only runs on a brand-new 0-page database before any tables or WAL headers are created
            if (pageCount == 0)
            {
                using var pragmaCmd = conn.CreateCommand();
                pragmaCmd.CommandText = "PRAGMA auto_vacuum = INCREMENTAL; PRAGMA journal_mode = WAL;";
                pragmaCmd.ExecuteNonQuery();
            }
        }
    }
    //public sealed class ODEliteTrackerDbContextFactory(string connectionString) : IDbContextFactory<ODEliteTrackerDbContext>
    //{       
    //    private static readonly SqlitePragmaInterceptor _pragmaInterceptor = new();
    //    private readonly DbContextOptions<ODEliteTrackerDbContext> _options =
    //            new DbContextOptionsBuilder<ODEliteTrackerDbContext>()
    //     .UseSqlite(connectionString, x => x.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
    //     .AddInterceptors(_pragmaInterceptor)
    //     .Options;

    //    public ODEliteTrackerDbContext CreateDbContext() => new(_options);
    //}
}
