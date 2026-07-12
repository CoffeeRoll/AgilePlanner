using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <inheritdoc />
    public partial class PokerSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Votes were per-card before rooms existed; they can't be mapped onto sessions
            // (the renamed column would point at session ids that don't exist), and they're
            // transient estimation data — start clean.
            migrationBuilder.Sql("DELETE FROM \"PokerVotes\";");

            migrationBuilder.DropColumn(
                name: "Points",
                table: "PokerVotes");

            migrationBuilder.DropColumn(
                name: "PokerRevealed",
                table: "Cards");

            migrationBuilder.RenameColumn(
                name: "CardId",
                table: "PokerVotes",
                newName: "PokerSessionId");

            migrationBuilder.AddColumn<string>(
                name: "Value",
                table: "PokerVotes",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "PokerSessions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProjectId = table.Column<long>(type: "bigint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    FacilitatorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CurrentCardId = table.Column<long>(type: "bigint", nullable: true),
                    Revealed = table.Column<bool>(type: "boolean", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<long>(type: "bigint", nullable: false),
                    CreatedByName = table.Column<string>(type: "text", nullable: false),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PokerSessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PokerSessions_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PokerVotes_PokerSessionId",
                table: "PokerVotes",
                column: "PokerSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_PokerSessions_ProjectId",
                table: "PokerSessions",
                column: "ProjectId");

            migrationBuilder.AddForeignKey(
                name: "FK_PokerVotes_PokerSessions_PokerSessionId",
                table: "PokerVotes",
                column: "PokerSessionId",
                principalTable: "PokerSessions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PokerVotes_PokerSessions_PokerSessionId",
                table: "PokerVotes");

            migrationBuilder.DropTable(
                name: "PokerSessions");

            migrationBuilder.DropIndex(
                name: "IX_PokerVotes_PokerSessionId",
                table: "PokerVotes");

            migrationBuilder.DropColumn(
                name: "Value",
                table: "PokerVotes");

            migrationBuilder.RenameColumn(
                name: "PokerSessionId",
                table: "PokerVotes",
                newName: "CardId");

            migrationBuilder.AddColumn<int>(
                name: "Points",
                table: "PokerVotes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "PokerRevealed",
                table: "Cards",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }
    }
}
