using Microsoft.EntityFrameworkCore;
using ODEliteTracker.Database.DTOs;
using ODJournalDatabase.Database;

namespace ODEliteTracker.Database
{
    public sealed class ODEliteTrackerDbContext(DbContextOptions options) : JournalContextBase(options)
    {
        public DbSet<InactiveDepotsDTO> InactiveDepots { get; set; }
        public DbSet<DepotShoppingListDTO> DepotShoppingList { get; set; }
        public DbSet<BGSTickData> TickData { get; set; }
        public DbSet<IgnoredBounties> IgnoredBounties { get; set; }
        public DbSet<SystemBookmarkDTO> SystemBookmarks { get; set; }
        public DbSet<SpanshRouteDTO> SpanshRoutes { get; set; }
        public DbSet<WatchedMarketDTO> WatchedMarkets { get; set; }
        public DbSet<BGSIgnoredSystemsDTO> BGSIgnoredSystems { get; set; }
        public DbSet<ColonisationBuildWishlistItemDTO> ColonisationWishList { get; set; }
        public DbSet<ColonisationRouteSystemDTO> ColonisationRouteSystems { get; set; }
        public DbSet<CartoIgnoredSystemsDTO> CartoIgnoredSystems { get; set; }
        public DbSet<BoxelBookmarkDTO> BoxelBookmarks => Set<BoxelBookmarkDTO>();
        public DbSet<SpanshBoxelCacheDTO> SpanshBoxelCache => Set<SpanshBoxelCacheDTO>();
        public DbSet<ColonyPlanDTO> ColonyPlans => Set<ColonyPlanDTO>();
        public DbSet<RouteBucketSystemDTO> RouteBucketSystems => Set<RouteBucketSystemDTO>();
        public DbSet<MarkedOrganicDTO> MarkedOrganics => Set<MarkedOrganicDTO>();
        public DbSet<RigMapDTO> RigMaps => Set<RigMapDTO>();
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder
                .Entity<SystemBookmarkDTO>()
                .HasMany(e => e.Bookmarks)
                .WithOne()
                .HasForeignKey(e => e.SystemAddress)
                .IsRequired()
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_SystemAddress");

            modelBuilder.Entity<ColonisationRouteSystemDTO>()
                .Property(c => c.CommanderId)
                .ValueGeneratedNever();

            modelBuilder.Entity<ColonisationRouteSystemDTO>()
                .Property(c => c.SystemAddress)
                .ValueGeneratedNever();

            modelBuilder.Entity<CartoIgnoredSystemsDTO>()
                .HasMany(e => e.Commanders)
                .WithMany()
                .UsingEntity("CommanderIgnoredSystems");

            modelBuilder.Entity<BoxelBookmarkDTO>(entity =>
            {
                entity.HasKey(e => e.BoxelId);

                // Store ulong values as TEXT in SQLite to prevent signed 64-bit overflow
                entity.Property(e => e.BoxelId).HasConversion<string>();
                entity.Property(e => e.SeedSystemAddress).HasConversion<string>();
            });

            base.OnModelCreating(modelBuilder);
        }
    }
}