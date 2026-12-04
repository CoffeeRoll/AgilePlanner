using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <inheritdoc />
    public partial class LinkTypeSetsOrder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "SetsOrder",
                table: "LinkTypes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // The built-ins that read as order: Blocks (1), Enables (2), Must be done before (4).
            // "Relates to" (3) is symmetric and keeps false. Custom types stay off until a system
            // admin turns them on.
            migrationBuilder.Sql("""
                UPDATE "LinkTypes" SET "SetsOrder" = TRUE WHERE "IsBuiltIn" AND "Id" IN (1, 2, 4);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SetsOrder",
                table: "LinkTypes");
        }
    }
}
