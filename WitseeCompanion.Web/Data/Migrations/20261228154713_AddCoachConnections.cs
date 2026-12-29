using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WitseeCompanion.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCoachConnections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "InputRevision",
                table: "CoachReviews",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Model",
                table: "CoachReviews",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PromptVersion",
                table: "CoachReviews",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SchemaVersion",
                table: "CoachReviews",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CoachConnections",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "TEXT", nullable: false),
                    EndpointId = table.Column<string>(type: "TEXT", nullable: false),
                    Destination = table.Column<string>(type: "TEXT", nullable: false),
                    ProviderKind = table.Column<string>(type: "TEXT", nullable: false),
                    Model = table.Column<string>(type: "TEXT", nullable: false),
                    ProtectedCredential = table.Column<string>(type: "TEXT", nullable: true),
                    Connected = table.Column<bool>(type: "INTEGER", nullable: false),
                    Version = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CoachConnections", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_CoachConnections_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CoachConnections");

            migrationBuilder.DropColumn(
                name: "InputRevision",
                table: "CoachReviews");

            migrationBuilder.DropColumn(
                name: "Model",
                table: "CoachReviews");

            migrationBuilder.DropColumn(
                name: "PromptVersion",
                table: "CoachReviews");

            migrationBuilder.DropColumn(
                name: "SchemaVersion",
                table: "CoachReviews");
        }
    }
}
