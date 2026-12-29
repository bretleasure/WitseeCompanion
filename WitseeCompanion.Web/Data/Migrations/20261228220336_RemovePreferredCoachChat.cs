using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WitseeCompanion.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemovePreferredCoachChat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Preserve the existing database defaults used by earlier app versions on rollback.
            migrationBuilder.Sql("""ALTER TABLE "CoachPreferences" DROP COLUMN "PreferredChat";""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PreferredChat",
                table: "CoachPreferences",
                type: "TEXT",
                nullable: false,
                defaultValue: "Any");
        }
    }
}
