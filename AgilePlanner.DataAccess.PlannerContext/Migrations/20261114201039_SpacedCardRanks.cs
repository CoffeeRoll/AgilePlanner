using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <summary>
    /// Gives every card a rank of its own in its project's order, with room around it, and
    /// indexes that order.
    /// </summary>
    /// <remarks>
    /// A card's place used to be a small whole number, renumbered across a board cell or a whole
    /// project on every drag, and shared between cells: each cell counted from zero. A drag now
    /// gives the moved card a number between its two neighbours' and writes nothing else, which
    /// needs every card to have a number of its own and space between them.
    ///
    /// The order every list shows today is kept: by the old number, then by id where two cards
    /// shared one, which is how each list already broke the tie. A card with no number goes
    /// last, as it was shown. Archived cards are ranked too, so that one restored later comes
    /// back where it was.
    /// </remarks>
    public partial class SpacedCardRanks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 65536 apart: the gap the application leaves when it hands out ranks afresh.
            migrationBuilder.Sql("""
                WITH ordered AS (
                    SELECT "Id",
                           ROW_NUMBER() OVER (
                               PARTITION BY "ProjectId" ORDER BY "SortOrder" NULLS LAST, "Id") AS place
                    FROM "Cards"
                )
                UPDATE "Cards" AS card
                SET "SortOrder" = ordered.place * 65536
                FROM ordered
                WHERE card."Id" = ordered."Id";
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Cards_ProjectId_SortOrder",
                table: "Cards",
                columns: new[] { "ProjectId", "SortOrder" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Cards_ProjectId_SortOrder",
                table: "Cards");
        }
    }
}
