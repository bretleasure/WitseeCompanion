using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WitseeCompanion.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddArchiveSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_BaselineExclusions",
                table: "BaselineExclusions");

            migrationBuilder.DropPrimaryKey(
                name: "PK_BallPhotos",
                table: "BallPhotos");

            migrationBuilder.AddColumn<DateTime>(
                name: "LastSyncAttemptAtUtc",
                table: "WitseeCredentials",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LastSyncResult",
                table: "WitseeCredentials",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RecheckRequested",
                table: "WitseeCredentials",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "SyncRequestedAtUtc",
                table: "WitseeCredentials",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceId",
                table: "BaselineExclusions",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "SourceId",
                table: "BallPhotos",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddPrimaryKey(
                name: "PK_BaselineExclusions",
                table: "BaselineExclusions",
                columns: new[] { "UserId", "SourceId", "SessionId" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_BallPhotos",
                table: "BallPhotos",
                columns: new[] { "UserId", "SourceId", "IsUserBall", "BallId" });

            migrationBuilder.Sql("""
                UPDATE "BaselineExclusions"
                SET "SourceId" = COALESCE(
                    (SELECT "ArchiveSourceId" FROM "WitseeCredentials" WHERE "UserId" = "BaselineExclusions"."UserId"),
                    (SELECT MIN("Id") FROM "ArchiveSources" WHERE "UserId" = "BaselineExclusions"."UserId" HAVING COUNT(*) = 1),
                    '')
                WHERE "SourceId" = '';

                UPDATE "BallPhotos"
                SET "SourceId" = COALESCE(
                    (SELECT "ArchiveSourceId" FROM "WitseeCredentials" WHERE "UserId" = "BallPhotos"."UserId"),
                    (SELECT MIN("Id") FROM "ArchiveSources" WHERE "UserId" = "BallPhotos"."UserId" HAVING COUNT(*) = 1),
                    '')
                WHERE "SourceId" = '';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_BaselineExclusions",
                table: "BaselineExclusions");

            migrationBuilder.DropPrimaryKey(
                name: "PK_BallPhotos",
                table: "BallPhotos");

            migrationBuilder.DropColumn(
                name: "LastSyncAttemptAtUtc",
                table: "WitseeCredentials");

            migrationBuilder.DropColumn(
                name: "LastSyncResult",
                table: "WitseeCredentials");

            migrationBuilder.DropColumn(
                name: "RecheckRequested",
                table: "WitseeCredentials");

            migrationBuilder.DropColumn(
                name: "SyncRequestedAtUtc",
                table: "WitseeCredentials");

            migrationBuilder.DropColumn(
                name: "SourceId",
                table: "BaselineExclusions");

            migrationBuilder.DropColumn(
                name: "SourceId",
                table: "BallPhotos");

            migrationBuilder.AddPrimaryKey(
                name: "PK_BaselineExclusions",
                table: "BaselineExclusions",
                columns: new[] { "UserId", "SessionId" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_BallPhotos",
                table: "BallPhotos",
                columns: new[] { "UserId", "IsUserBall", "BallId" });
        }
    }
}
