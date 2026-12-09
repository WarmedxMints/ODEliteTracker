using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODEliteTracker.Migrations
{
    /// <inheritdoc />
    public partial class EdsmCommanerProperties : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "JournalCommander");

            migrationBuilder.AlterColumn<int>(
                name: "UseEDDN",
                table: "JournalCommanders",
                type: "INTEGER",
                nullable: false,
                defaultValue: -1,
                oldClrType: typeof(int),
                oldType: "INTEGER");

            migrationBuilder.AddColumn<string>(
                name: "EdsmApiKey",
                table: "JournalCommanders",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "EdsmCommanderName",
                table: "JournalCommanders",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "UseEDSM",
                table: "JournalCommanders",
                type: "INTEGER",
                nullable: false,
                defaultValue: -1);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EdsmApiKey",
                table: "JournalCommanders");

            migrationBuilder.DropColumn(
                name: "EdsmCommanderName",
                table: "JournalCommanders");

            migrationBuilder.DropColumn(
                name: "UseEDSM",
                table: "JournalCommanders");

            migrationBuilder.AlterColumn<int>(
                name: "UseEDDN",
                table: "JournalCommanders",
                type: "INTEGER",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "INTEGER",
                oldDefaultValue: -1);

            migrationBuilder.CreateTable(
                name: "JournalCommander",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    IsHidden = table.Column<bool>(type: "INTEGER", nullable: false),
                    JournalPath = table.Column<string>(type: "TEXT", nullable: false),
                    LastFile = table.Column<string>(type: "TEXT", nullable: false),
                    MigratedTo = table.Column<int>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    UseCAPI = table.Column<bool>(type: "INTEGER", nullable: false),
                    UseEddn = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: -1)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JournalCommander", x => x.Id);
                });
        }
    }
}
