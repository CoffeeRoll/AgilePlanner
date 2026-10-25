using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <inheritdoc />
    public partial class EpicTypeColors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // AP-27: Epic was blue, too close to Feature; it takes purple and Program Epic a
            // deeper purple. The client reads built-in colors from code, so these rows only
            // keep the table in step with it.
            migrationBuilder.UpdateData(
                table: "CardTypeDefinitions",
                keyColumn: "Id",
                keyValue: 3L,
                column: "Color",
                value: "#7E57C2");

            migrationBuilder.UpdateData(
                table: "CardTypeDefinitions",
                keyColumn: "Id",
                keyValue: 5L,
                column: "Color",
                value: "#5E35B1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "CardTypeDefinitions",
                keyColumn: "Id",
                keyValue: 3L,
                column: "Color",
                value: "#1B6EC2");

            migrationBuilder.UpdateData(
                table: "CardTypeDefinitions",
                keyColumn: "Id",
                keyValue: 5L,
                column: "Color",
                value: "#7E57C2");
        }
    }
}
