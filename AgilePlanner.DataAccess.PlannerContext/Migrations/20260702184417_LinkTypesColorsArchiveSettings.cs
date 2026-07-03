using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <inheritdoc />
    public partial class LinkTypesColorsArchiveSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ArchiveDeletedCards",
                table: "Projects",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Color",
                table: "Cards",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "LinkTypes",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProjectId = table.Column<long>(type: "bigint", nullable: true),
                    ForwardLabel = table.Column<string>(type: "text", nullable: false),
                    ReverseLabel = table.Column<string>(type: "text", nullable: false),
                    IsBuiltIn = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LinkTypes", x => x.Id);
                });

            // Seed the undeletable built-in relations with fixed ids, then move the identity
            // sequence past them so custom types don't collide.
            migrationBuilder.Sql("""
                INSERT INTO "LinkTypes" ("Id", "ProjectId", "ForwardLabel", "ReverseLabel", "IsBuiltIn")
                OVERRIDING SYSTEM VALUE VALUES
                  (1, NULL, 'Blocks', 'Is blocked by', TRUE),
                  (2, NULL, 'Enables', 'Is enabled by', TRUE),
                  (3, NULL, 'Relates to', 'Relates to', TRUE),
                  (4, NULL, 'Must be done before', 'Must be done after', TRUE);
                SELECT setval(pg_get_serial_sequence('"LinkTypes"', 'Id'), 100, true);
                """);

            migrationBuilder.AddColumn<long>(
                name: "LinkTypeId",
                table: "CardLinks",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            // Convert the old enum values: 0 (Blocks) -> built-in 1; 1 (RelatesTo) -> built-in 3.
            migrationBuilder.Sql("""
                UPDATE "CardLinks" SET "LinkTypeId" = CASE "Type" WHEN 0 THEN 1 WHEN 1 THEN 3 ELSE 3 END;
                """);

            migrationBuilder.DropColumn(
                name: "Type",
                table: "CardLinks");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LinkTypes");

            migrationBuilder.DropColumn(
                name: "ArchiveDeletedCards",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "Color",
                table: "Cards");

            migrationBuilder.DropColumn(
                name: "LinkTypeId",
                table: "CardLinks");

            migrationBuilder.AddColumn<int>(
                name: "Type",
                table: "CardLinks",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }
    }
}
