using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <summary>
    /// Makes a card's number unique within its project, which a ref (AGP-42) has always assumed.
    /// </summary>
    /// <remarks>
    /// Nothing enforced it before, and a number was "the highest so far, plus one", so two cards
    /// created in the same moment could be given the same one. Any such pair has to be separated
    /// before the index can be made unique, or the index cannot be built and the upgrade stops.
    /// </remarks>
    public partial class UniqueCardNumbers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Cards_ProjectId_Number",
                table: "Cards");

            // Where cards share a number, the one created first keeps it, so the ref people have
            // been using still opens the same card. Each later one takes the next free number in
            // its project, deleted cards counted, as a newly created card would. Changes nothing
            // when no number is shared, which is the expected case.
            migrationBuilder.Sql("""
                WITH ranked AS (
                    SELECT "Id", "ProjectId",
                           ROW_NUMBER() OVER (PARTITION BY "ProjectId", "Number" ORDER BY "Id") AS copy
                    FROM "Cards"
                ),
                extra AS (
                    SELECT "Id", "ProjectId",
                           ROW_NUMBER() OVER (PARTITION BY "ProjectId" ORDER BY "Id") AS place
                    FROM ranked
                    WHERE copy > 1
                ),
                highest AS (
                    SELECT "ProjectId", MAX("Number") AS number
                    FROM "Cards"
                    GROUP BY "ProjectId"
                )
                UPDATE "Cards" AS card
                SET "Number" = highest.number + extra.place
                FROM extra
                JOIN highest ON highest."ProjectId" = extra."ProjectId"
                WHERE card."Id" = extra."Id";
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Cards_ProjectId_Number",
                table: "Cards",
                columns: new[] { "ProjectId", "Number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Cards_ProjectId_Number",
                table: "Cards");

            migrationBuilder.CreateIndex(
                name: "IX_Cards_ProjectId_Number",
                table: "Cards",
                columns: new[] { "ProjectId", "Number" });
        }
    }
}
