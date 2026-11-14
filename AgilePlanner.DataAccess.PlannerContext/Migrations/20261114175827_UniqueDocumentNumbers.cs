using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <summary>
    /// Makes the number of a test plan, a test run and a step set unique within its project, as
    /// a requirement's and a card's already are.
    /// </summary>
    /// <remarks>
    /// Each is numbered as "the highest so far, plus one", so two created in the same moment
    /// could be given the same number. Any such pair has to be separated before the index can
    /// be made unique, or the index cannot be built and the upgrade stops.
    /// </remarks>
    public partial class UniqueDocumentNumbers : Migration
    {
        /// <summary>
        /// Where rows of a table share a number, the one created first keeps it, so the ref
        /// people have been using still opens the same thing. Each later one takes the next
        /// free number in its project, deleted rows counted, as a newly created row would.
        /// Changes nothing when no number is shared, which is the expected case.
        /// </summary>
        private static string SeparateSharedNumbers(string table) => $"""
            WITH ranked AS (
                SELECT "Id", "ProjectId",
                       ROW_NUMBER() OVER (PARTITION BY "ProjectId", "Number" ORDER BY "Id") AS copy
                FROM "{table}"
            ),
            extra AS (
                SELECT "Id", "ProjectId",
                       ROW_NUMBER() OVER (PARTITION BY "ProjectId" ORDER BY "Id") AS place
                FROM ranked
                WHERE copy > 1
            ),
            highest AS (
                SELECT "ProjectId", MAX("Number") AS number
                FROM "{table}"
                GROUP BY "ProjectId"
            )
            UPDATE "{table}" AS item
            SET "Number" = highest.number + extra.place
            FROM extra
            JOIN highest ON highest."ProjectId" = extra."ProjectId"
            WHERE item."Id" = extra."Id";
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TestStepTemplates_ProjectId",
                table: "TestStepTemplates");

            migrationBuilder.DropIndex(
                name: "IX_TestPlans_ProjectId",
                table: "TestPlans");

            migrationBuilder.Sql(SeparateSharedNumbers("TestStepTemplates"));
            migrationBuilder.Sql(SeparateSharedNumbers("TestRuns"));
            migrationBuilder.Sql(SeparateSharedNumbers("TestPlans"));

            migrationBuilder.CreateIndex(
                name: "IX_TestStepTemplates_ProjectId_Number",
                table: "TestStepTemplates",
                columns: new[] { "ProjectId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TestRuns_ProjectId_Number",
                table: "TestRuns",
                columns: new[] { "ProjectId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TestPlans_ProjectId_Number",
                table: "TestPlans",
                columns: new[] { "ProjectId", "Number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TestStepTemplates_ProjectId_Number",
                table: "TestStepTemplates");

            migrationBuilder.DropIndex(
                name: "IX_TestRuns_ProjectId_Number",
                table: "TestRuns");

            migrationBuilder.DropIndex(
                name: "IX_TestPlans_ProjectId_Number",
                table: "TestPlans");

            migrationBuilder.CreateIndex(
                name: "IX_TestStepTemplates_ProjectId",
                table: "TestStepTemplates",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_TestPlans_ProjectId",
                table: "TestPlans",
                column: "ProjectId");
        }
    }
}
