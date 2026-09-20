using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <inheritdoc />
    public partial class TaskStateSystem : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MappedState",
                table: "Columns",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "State",
                table: "Cards",
                type: "text",
                nullable: false,
                defaultValue: "New");

            // Backfill: columns map to a state named after themselves, except each board's
            // first column ("New" - where cards start) and last column ("Closed" - the old
            // "last column = done" rule this system replaces).
            migrationBuilder.Sql("""
                UPDATE "Columns" SET "MappedState" = "Name";

                UPDATE "Columns" c SET "MappedState" = 'New'
                FROM (SELECT "BoardId", MIN("Position") AS pos FROM "Columns" GROUP BY "BoardId") f
                WHERE c."BoardId" = f."BoardId" AND c."Position" = f.pos;

                UPDATE "Columns" c SET "MappedState" = 'Closed'
                FROM (SELECT "BoardId", MAX("Position") AS pos FROM "Columns" GROUP BY "BoardId") l
                WHERE c."BoardId" = l."BoardId" AND c."Position" = l.pos;
                """);

            // Backfill: completed cards are Closed; the rest take their column's state.
            migrationBuilder.Sql("""
                UPDATE "Cards" SET "State" = CASE
                    WHEN "CompletedAt" IS NOT NULL THEN 'Closed'
                    WHEN "ColumnId" IS NOT NULL THEN COALESCE(
                        (SELECT col."MappedState" FROM "Columns" col WHERE col."Id" = "Cards"."ColumnId"), 'New')
                    ELSE 'New'
                END;
                """);

            migrationBuilder.CreateTable(
                name: "WorkflowStates",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProjectId = table.Column<long>(type: "bigint", nullable: false),
                    CardType = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    IsFixed = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkflowStates", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WorkflowStates");

            migrationBuilder.DropColumn(
                name: "MappedState",
                table: "Columns");

            migrationBuilder.DropColumn(
                name: "State",
                table: "Cards");
        }
    }
}
