using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODEliteTracker.Migrations
{
    /// <inheritdoc />
    public partial class AddBoxelBookmarks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BoxelBookmarks",
                columns: table => new
                {
                    BoxelId = table.Column<string>(type: "TEXT", nullable: false),
                    BoxelName = table.Column<string>(type: "TEXT", nullable: false),
                    MassCode = table.Column<char>(type: "TEXT", nullable: false),
                    SeedSystemAddress = table.Column<string>(type: "TEXT", nullable: false),
                    SeedSystemName = table.Column<string>(type: "TEXT", nullable: false),
                    SeedX = table.Column<double>(type: "REAL", nullable: false),
                    SeedY = table.Column<double>(type: "REAL", nullable: false),
                    SeedZ = table.Column<double>(type: "REAL", nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Note = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BoxelBookmarks", x => x.BoxelId);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BoxelBookmarks");
        }
    }
}