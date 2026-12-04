using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODEliteTracker.Migrations
{
    /// <inheritdoc />
    public partial class UpdatedJournalIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_JournalEntries_Offset",
                table: "JournalEntries");

            migrationBuilder.DropIndex(
                name: "IX_JournalEntries_TimeStamp",
                table: "JournalEntries");

            migrationBuilder.CreateIndex(
                name: "IX_JournalEntries_CommanderID_EventTypeId_TimeStamp",
                table: "JournalEntries",
                columns: new[] { "CommanderID", "EventTypeId", "TimeStamp" });

            migrationBuilder.CreateIndex(
                name: "IX_JournalEntries_EventTypeId_TimeStamp_Filename",
                table: "JournalEntries",
                columns: new[] { "EventTypeId", "TimeStamp", "Filename" },
                filter: "[EventTypeId] IN (98, 225)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_JournalEntries_CommanderID_EventTypeId_TimeStamp",
                table: "JournalEntries");

            migrationBuilder.DropIndex(
                name: "IX_JournalEntries_EventTypeId_TimeStamp_Filename",
                table: "JournalEntries");

            migrationBuilder.CreateIndex(
                name: "IX_JournalEntries_Offset",
                table: "JournalEntries",
                column: "Offset");

            migrationBuilder.CreateIndex(
                name: "IX_JournalEntries_TimeStamp",
                table: "JournalEntries",
                column: "TimeStamp");
        }
    }
}
