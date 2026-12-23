using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODEliteTracker.Migrations
{
    /// <inheritdoc />
    public partial class AddRouteBucketColonies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ClaimFactions",
                table: "RouteBucketSystems",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "Colony",
                table: "RouteBucketSystems",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ControllingFaction",
                table: "RouteBucketSystems",
                type: "TEXT",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ClaimFactions",
                table: "RouteBucketSystems");

            migrationBuilder.DropColumn(
                name: "Colony",
                table: "RouteBucketSystems");

            migrationBuilder.DropColumn(
                name: "ControllingFaction",
                table: "RouteBucketSystems");
        }
    }
}
