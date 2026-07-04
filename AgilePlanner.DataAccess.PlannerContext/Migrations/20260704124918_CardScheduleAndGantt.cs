using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <inheritdoc />
    public partial class CardScheduleAndGantt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "EnableGantt",
                table: "Projects",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "DueDate",
                table: "Cards",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StartDate",
                table: "Cards",
                type: "timestamp with time zone",
                nullable: true);

            // Timeline on for the time-based template (Waterfall) and Generic (everything on);
            // opt-in elsewhere (types: 2=Waterfall, 4=Generic).
            migrationBuilder.Sql("""
                UPDATE "Projects" SET "EnableGantt" = "Type" IN (2, 4);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EnableGantt",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "DueDate",
                table: "Cards");

            migrationBuilder.DropColumn(
                name: "StartDate",
                table: "Cards");
        }
    }
}
