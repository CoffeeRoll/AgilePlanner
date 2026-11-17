using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <summary>
    /// Gives a foreign key to each row a card names by id, and to what belongs to a project or
    /// a board.
    /// </summary>
    /// <remarks>
    /// Nothing enforced these before, so a card may already name a column, a lane or another
    /// card that has since been removed. Each such reference is cleared first. That is what the
    /// constraint itself does from here on when the named row is removed, and without it the
    /// constraint could not be added and the upgrade would stop. No row is deleted.
    ///
    /// A card, sprint, column or lane whose project or board does not exist cannot be repaired
    /// that way. Projects and boards are archived, never removed, so nothing in the application
    /// could have produced one. If one exists, the upgrade stops and names the constraint.
    /// </remarks>
    public partial class CardForeignKeys : Migration
    {
        /// <summary>
        /// Clears a card's reference to a row that is not there.
        /// </summary>
        private static string ClearMissing(string column, string table) => $"""
            UPDATE "Cards" AS card
            SET "{column}" = NULL
            WHERE card."{column}" IS NOT NULL
              AND NOT EXISTS (SELECT 1 FROM "{table}" AS named WHERE named."Id" = card."{column}");
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(ClearMissing("BoardId", "Boards"));
            migrationBuilder.Sql(ClearMissing("ColumnId", "Columns"));
            migrationBuilder.Sql(ClearMissing("SwimlaneId", "Swimlanes"));
            migrationBuilder.Sql(ClearMissing("SprintId", "Sprints"));
            migrationBuilder.Sql(ClearMissing("EpicId", "Cards"));
            migrationBuilder.Sql(ClearMissing("ParentId", "Cards"));
            migrationBuilder.Sql(ClearMissing("ProgramEpicId", "Cards"));

            migrationBuilder.CreateIndex(
                name: "IX_Cards_SwimlaneId",
                table: "Cards",
                column: "SwimlaneId");

            migrationBuilder.AddForeignKey(
                name: "FK_Cards_Boards_BoardId",
                table: "Cards",
                column: "BoardId",
                principalTable: "Boards",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Cards_Cards_EpicId",
                table: "Cards",
                column: "EpicId",
                principalTable: "Cards",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Cards_Cards_ParentId",
                table: "Cards",
                column: "ParentId",
                principalTable: "Cards",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Cards_Cards_ProgramEpicId",
                table: "Cards",
                column: "ProgramEpicId",
                principalTable: "Cards",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Cards_Columns_ColumnId",
                table: "Cards",
                column: "ColumnId",
                principalTable: "Columns",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Cards_Projects_ProjectId",
                table: "Cards",
                column: "ProjectId",
                principalTable: "Projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Cards_Sprints_SprintId",
                table: "Cards",
                column: "SprintId",
                principalTable: "Sprints",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Cards_Swimlanes_SwimlaneId",
                table: "Cards",
                column: "SwimlaneId",
                principalTable: "Swimlanes",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Columns_Boards_BoardId",
                table: "Columns",
                column: "BoardId",
                principalTable: "Boards",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Sprints_Projects_ProjectId",
                table: "Sprints",
                column: "ProjectId",
                principalTable: "Projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Swimlanes_Boards_BoardId",
                table: "Swimlanes",
                column: "BoardId",
                principalTable: "Boards",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Cards_Boards_BoardId",
                table: "Cards");

            migrationBuilder.DropForeignKey(
                name: "FK_Cards_Cards_EpicId",
                table: "Cards");

            migrationBuilder.DropForeignKey(
                name: "FK_Cards_Cards_ParentId",
                table: "Cards");

            migrationBuilder.DropForeignKey(
                name: "FK_Cards_Cards_ProgramEpicId",
                table: "Cards");

            migrationBuilder.DropForeignKey(
                name: "FK_Cards_Columns_ColumnId",
                table: "Cards");

            migrationBuilder.DropForeignKey(
                name: "FK_Cards_Projects_ProjectId",
                table: "Cards");

            migrationBuilder.DropForeignKey(
                name: "FK_Cards_Sprints_SprintId",
                table: "Cards");

            migrationBuilder.DropForeignKey(
                name: "FK_Cards_Swimlanes_SwimlaneId",
                table: "Cards");

            migrationBuilder.DropForeignKey(
                name: "FK_Columns_Boards_BoardId",
                table: "Columns");

            migrationBuilder.DropForeignKey(
                name: "FK_Sprints_Projects_ProjectId",
                table: "Sprints");

            migrationBuilder.DropForeignKey(
                name: "FK_Swimlanes_Boards_BoardId",
                table: "Swimlanes");

            migrationBuilder.DropIndex(
                name: "IX_Cards_SwimlaneId",
                table: "Cards");
        }
    }
}
