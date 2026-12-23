using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WitseeCompanion.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddArchiveDeletions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ArchivedDeletions",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "TEXT", nullable: false),
                    SourceId = table.Column<string>(type: "TEXT", nullable: false),
                    SessionId = table.Column<long>(type: "INTEGER", nullable: false),
                    ThrowId = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArchivedDeletions", x => new { x.UserId, x.SourceId, x.SessionId, x.ThrowId });
                    table.ForeignKey(
                        name: "FK_ArchivedDeletions_ArchiveSources_UserId_SourceId",
                        columns: x => new { x.UserId, x.SourceId },
                        principalTable: "ArchiveSources",
                        principalColumns: new[] { "UserId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ArchivedDeletions");
        }
    }
}
