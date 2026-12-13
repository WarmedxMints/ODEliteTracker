using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODEliteTracker.Migrations
{
    /// <inheritdoc />
    public partial class AddSpanshBoxelCache : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SpanshBoxelCache",
                columns: table => new
                {
                    BoxelId = table.Column<long>(type: "INTEGER", nullable: false),
                    IncludesNeighbours = table.Column<bool>(type: "INTEGER", nullable: false),
                    LastAccessedUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    CachedAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    CompressedSystems = table.Column<byte[]>(type: "BLOB", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SpanshBoxelCache", x => x.BoxelId);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SpanshBoxelCache");
        }
    }
}