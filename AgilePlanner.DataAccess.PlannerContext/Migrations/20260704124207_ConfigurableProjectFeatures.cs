using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <inheritdoc />
    public partial class ConfigurableProjectFeatures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DefaultCardType",
                table: "Projects",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "EnableEpics",
                table: "Projects",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "EnablePoker",
                table: "Projects",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "EnableReports",
                table: "Projects",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "EnableSprints",
                table: "Projects",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "EnableStoryPoints",
                table: "Projects",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "EnforceWipLimits",
                table: "Projects",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Backfill from the type templates so existing projects keep their current
            // behavior exactly (types: 0=Kanban, 1=Scrum, 2=Waterfall, 3=IssueTracker, 4=Generic).
            migrationBuilder.Sql("""
                UPDATE "Projects" SET
                    "EnableSprints"     = "Type" IN (1, 4),
                    "EnableEpics"       = "Type" IN (0, 1, 2, 4),
                    "EnableStoryPoints" = "Type" IN (0, 1, 4),
                    "EnablePoker"       = "Type" IN (0, 1, 4),
                    "EnableReports"     = "Type" IN (1, 4),
                    "EnforceWipLimits"  = "Type" = 0,
                    "DefaultCardType"   = CASE WHEN "Type" = 3 THEN 1 ELSE 0 END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DefaultCardType",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "EnableEpics",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "EnablePoker",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "EnableReports",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "EnableSprints",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "EnableStoryPoints",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "EnforceWipLimits",
                table: "Projects");
        }
    }
}
