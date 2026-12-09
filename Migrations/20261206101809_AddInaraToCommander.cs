using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODEliteTracker.Migrations
{
    /// <inheritdoc />
    public partial class AddInaraToCommander : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "InaraApiKey",
                table: "JournalCommanders",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "InaraCommanderName",
                table: "JournalCommanders",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "LastInaraSyncUtc",
                table: "JournalCommanders",
                type: "TEXT",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<bool>(
                name: "UseInara",
                table: "JournalCommanders",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "InaraApiKey",
                table: "JournalCommanders");

            migrationBuilder.DropColumn(
                name: "InaraCommanderName",
                table: "JournalCommanders");

            migrationBuilder.DropColumn(
                name: "LastInaraSyncUtc",
                table: "JournalCommanders");

            migrationBuilder.DropColumn(
                name: "UseInara",
                table: "JournalCommanders");
        }
    }
}
