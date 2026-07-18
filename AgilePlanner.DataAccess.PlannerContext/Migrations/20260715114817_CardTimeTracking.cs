using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <inheritdoc />
    public partial class CardTimeTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AllocatedMinutes",
                table: "Cards",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SpentMinutes",
                table: "Cards",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AllocatedMinutes",
                table: "Cards");

            migrationBuilder.DropColumn(
                name: "SpentMinutes",
                table: "Cards");
        }
    }
}
