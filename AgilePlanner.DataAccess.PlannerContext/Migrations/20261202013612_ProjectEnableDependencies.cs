using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <inheritdoc />
    public partial class ProjectEnableDependencies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "EnableDependencies",
                table: "Projects",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            // Every regular project had the page before it could be turned off, so it stays on.
            // Programs (Type 5) never showed it, and a new program starts with it off.
            migrationBuilder.Sql("""
                UPDATE "Projects" SET "EnableDependencies" = FALSE WHERE "Type" = 5;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EnableDependencies",
                table: "Projects");
        }
    }
}
