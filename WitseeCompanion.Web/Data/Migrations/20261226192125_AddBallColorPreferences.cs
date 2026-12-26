using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WitseeCompanion.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddBallColorPreferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BallColorPreferences",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "TEXT", nullable: false),
                    SourceId = table.Column<string>(type: "TEXT", nullable: false),
                    IsUserBall = table.Column<bool>(type: "INTEGER", nullable: false),
                    BallId = table.Column<long>(type: "INTEGER", nullable: false),
                    Color = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BallColorPreferences", x => new { x.UserId, x.SourceId, x.IsUserBall, x.BallId });
                    table.ForeignKey(
                        name: "FK_BallColorPreferences_ArchiveSources_UserId_SourceId",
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
                name: "BallColorPreferences");
        }
    }
}
