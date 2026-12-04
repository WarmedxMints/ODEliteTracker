using Microsoft.EntityFrameworkCore;

namespace ODEliteTracker.Database
{
    public sealed class ODEliteTrackerDbContextFactory(string connectionString) : IDbContextFactory<ODEliteTrackerDbContext>
    {
        private static readonly SqlitePragmaInterceptor _pragmaInterceptor = new();
        private readonly DbContextOptions<ODEliteTrackerDbContext> _options =
                new DbContextOptionsBuilder<ODEliteTrackerDbContext>()
         .UseSqlite(connectionString, x => x.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
         .AddInterceptors(_pragmaInterceptor)
         .Options;

        public ODEliteTrackerDbContext CreateDbContext() => new(_options);
    }
}
