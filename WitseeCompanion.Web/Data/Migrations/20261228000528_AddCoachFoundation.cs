using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WitseeCompanion.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCoachFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CoachPreferences",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "TEXT", nullable: false),
                    PreferredChat = table.Column<string>(type: "TEXT", nullable: false),
                    PreviousSessionCount = table.Column<int>(type: "INTEGER", nullable: false),
                    IncludeBaseline = table.Column<bool>(type: "INTEGER", nullable: false),
                    CompareBalls = table.Column<bool>(type: "INTEGER", nullable: false),
                    Handedness = table.Column<string>(type: "TEXT", nullable: true),
                    DeliveryStyle = table.Column<string>(type: "TEXT", nullable: true),
                    Experience = table.Column<string>(type: "TEXT", nullable: true),
                    Goals = table.Column<string>(type: "TEXT", nullable: true),
                    IncludeCurrentNotes = table.Column<bool>(type: "INTEGER", nullable: false),
                    IncludePreviousNotes = table.Column<bool>(type: "INTEGER", nullable: false),
                    IncludePreviousFeedback = table.Column<bool>(type: "INTEGER", nullable: false),
                    PreviousReviewCount = table.Column<int>(type: "INTEGER", nullable: false),
                    CustomPrompt = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CoachPreferences", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_CoachPreferences_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CoachReviews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<string>(type: "TEXT", nullable: false),
                    SourceId = table.Column<string>(type: "TEXT", nullable: false),
                    SessionId = table.Column<long>(type: "INTEGER", nullable: false),
                    Markdown = table.Column<string>(type: "TEXT", nullable: false),
                    Origin = table.Column<string>(type: "TEXT", nullable: false),
                    Provider = table.Column<string>(type: "TEXT", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ModifiedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Version = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CoachReviews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CoachReviews_ArchivedSessions_UserId_SourceId_SessionId",
                        columns: x => new { x.UserId, x.SourceId, x.SessionId },
                        principalTable: "ArchivedSessions",
                        principalColumns: new[] { "UserId", "SourceId", "SessionId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SessionNotes",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "TEXT", nullable: false),
                    SourceId = table.Column<string>(type: "TEXT", nullable: false),
                    SessionId = table.Column<long>(type: "INTEGER", nullable: false),
                    Text = table.Column<string>(type: "TEXT", nullable: false),
                    ModifiedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Version = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessionNotes", x => new { x.UserId, x.SourceId, x.SessionId });
                    table.ForeignKey(
                        name: "FK_SessionNotes_ArchivedSessions_UserId_SourceId_SessionId",
                        columns: x => new { x.UserId, x.SourceId, x.SessionId },
                        principalTable: "ArchivedSessions",
                        principalColumns: new[] { "UserId", "SourceId", "SessionId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CoachReviews_UserId_SourceId_SessionId",
                table: "CoachReviews",
                columns: new[] { "UserId", "SourceId", "SessionId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CoachPreferences");

            migrationBuilder.DropTable(
                name: "CoachReviews");

            migrationBuilder.DropTable(
                name: "SessionNotes");
        }
    }
}
