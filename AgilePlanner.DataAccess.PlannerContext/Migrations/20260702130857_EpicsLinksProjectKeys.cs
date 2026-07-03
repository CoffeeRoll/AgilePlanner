using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <inheritdoc />
    public partial class EpicsLinksProjectKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Key",
                table: "Projects",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<long>(
                name: "EpicId",
                table: "Cards",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Number",
                table: "Cards",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "CardLinks",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SourceCardId = table.Column<long>(type: "bigint", nullable: false),
                    TargetCardId = table.Column<long>(type: "bigint", nullable: false),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardLinks", x => x.Id);
                });

            // Backfill: existing projects predate keys — give each a stable fallback key ("P<id>").
            migrationBuilder.Sql("""
                UPDATE "Projects" SET "Key" = 'P' || "Id" WHERE "Key" = '';
                """);

            // Backfill: number existing cards per project in creation (id) order.
            migrationBuilder.Sql("""
                UPDATE "Cards" c SET "Number" = sub.rn
                FROM (SELECT "Id", ROW_NUMBER() OVER (PARTITION BY "ProjectId" ORDER BY "Id") AS rn FROM "Cards") sub
                WHERE c."Id" = sub."Id" AND c."Number" = 0;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CardLinks");

            migrationBuilder.DropColumn(
                name: "Key",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "EpicId",
                table: "Cards");

            migrationBuilder.DropColumn(
                name: "Number",
                table: "Cards");
        }
    }
}
