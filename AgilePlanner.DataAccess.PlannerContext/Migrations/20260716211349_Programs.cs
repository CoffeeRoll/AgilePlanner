using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <inheritdoc />
    public partial class Programs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsProgramCreator",
                table: "Users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsProjectCreator",
                table: "Users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<long>(
                name: "ProgramEpicId",
                table: "Cards",
                type: "bigint",
                nullable: true);

            // Parenting is now exclusively program->child (a project may only be parented to
            // a Program, managed via the program child endpoints). Pre-Programs installs
            // could point ParentProjectId at any project for settings inheritance - those
            // legacy links are invalid under the new rules, so clear them.
            migrationBuilder.Sql("UPDATE \"Projects\" SET \"ParentProjectId\" = NULL WHERE \"ParentProjectId\" IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsProgramCreator",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "IsProjectCreator",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "ProgramEpicId",
                table: "Cards");
        }
    }
}
