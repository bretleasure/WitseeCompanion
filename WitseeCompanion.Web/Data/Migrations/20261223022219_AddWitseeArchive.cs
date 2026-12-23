using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WitseeCompanion.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddWitseeArchive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ArchiveSourceId",
                table: "WitseeCredentials",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ArchiveSources",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "TEXT", nullable: false),
                    Id = table.Column<string>(type: "TEXT", nullable: false),
                    LastImportAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastSuccessfulImportAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastImportIncomplete = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArchiveSources", x => new { x.UserId, x.Id });
                    table.ForeignKey(
                        name: "FK_ArchiveSources_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ArchivedSessions",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "TEXT", nullable: false),
                    SourceId = table.Column<string>(type: "TEXT", nullable: false),
                    SessionId = table.Column<long>(type: "INTEGER", nullable: false),
                    DiscoveryJson = table.Column<string>(type: "TEXT", nullable: false),
                    SessionJson = table.Column<string>(type: "TEXT", nullable: false),
                    HasDetails = table.Column<bool>(type: "INTEGER", nullable: false),
                    ThrowsComplete = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArchivedSessions", x => new { x.UserId, x.SourceId, x.SessionId });
                    table.ForeignKey(
                        name: "FK_ArchivedSessions_ArchiveSources_UserId_SourceId",
                        columns: x => new { x.UserId, x.SourceId },
                        principalTable: "ArchiveSources",
                        principalColumns: new[] { "UserId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ArchivedThrows",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "TEXT", nullable: false),
                    SourceId = table.Column<string>(type: "TEXT", nullable: false),
                    SessionId = table.Column<long>(type: "INTEGER", nullable: false),
                    ThrowId = table.Column<long>(type: "INTEGER", nullable: false),
                    SummaryJson = table.Column<string>(type: "TEXT", nullable: false),
                    CalculationJson = table.Column<string>(type: "TEXT", nullable: true),
                    VisualizationJson = table.Column<string>(type: "TEXT", nullable: true),
                    VisualizationSampleCount = table.Column<int>(type: "INTEGER", nullable: false),
                    CalculationIncomplete = table.Column<bool>(type: "INTEGER", nullable: false),
                    VisualizationIncomplete = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArchivedThrows", x => new { x.UserId, x.SourceId, x.SessionId, x.ThrowId });
                    table.ForeignKey(
                        name: "FK_ArchivedThrows_ArchivedSessions_UserId_SourceId_SessionId",
                        columns: x => new { x.UserId, x.SourceId, x.SessionId },
                        principalTable: "ArchivedSessions",
                        principalColumns: new[] { "UserId", "SourceId", "SessionId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WitseeCredentials_UserId_ArchiveSourceId",
                table: "WitseeCredentials",
                columns: new[] { "UserId", "ArchiveSourceId" });

            migrationBuilder.AddForeignKey(
                name: "FK_WitseeCredentials_ArchiveSources_UserId_ArchiveSourceId",
                table: "WitseeCredentials",
                columns: new[] { "UserId", "ArchiveSourceId" },
                principalTable: "ArchiveSources",
                principalColumns: new[] { "UserId", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_WitseeCredentials_ArchiveSources_UserId_ArchiveSourceId",
                table: "WitseeCredentials");

            migrationBuilder.DropTable(
                name: "ArchivedThrows");

            migrationBuilder.DropTable(
                name: "ArchivedSessions");

            migrationBuilder.DropTable(
                name: "ArchiveSources");

            migrationBuilder.DropIndex(
                name: "IX_WitseeCredentials_UserId_ArchiveSourceId",
                table: "WitseeCredentials");

            migrationBuilder.DropColumn(
                name: "ArchiveSourceId",
                table: "WitseeCredentials");
        }
    }
}
