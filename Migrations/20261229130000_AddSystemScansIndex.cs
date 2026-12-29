using Microsoft.EntityFrameworkCore.Migrations;
using ODEliteTracker.Database;

#nullable disable

namespace ODEliteTracker.Migrations
{
    /// <inheritdoc />
    public partial class AddSystemScansIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A smaller one that was only ever in test builds
            migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_JournalEntries_ScanSystem\";");
            // Entity Framework has no way to describe an index on part of a column's text, so it isn't in the model
            migrationBuilder.Sql($"CREATE INDEX \"IX_JournalEntries_SystemScans\" ON \"JournalEntries\" ({ODEliteTrackerDatabaseProvider.ScanSystemSql}) WHERE {ODEliteTrackerDatabaseProvider.ScanFilterSql};");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX \"IX_JournalEntries_SystemScans\";");
        }
    }
}
