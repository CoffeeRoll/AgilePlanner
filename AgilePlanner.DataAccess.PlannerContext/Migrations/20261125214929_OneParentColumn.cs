using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <summary>
    /// Gives each card one parent column, ParentId, in place of three (Specs/CardHierarchy.md,
    /// "Migration", step 3).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A card's program epic, then its epic, become its parent. No live card has both: epics never
    /// had an epic, and work never had a program epic. If one ever does, its program epic is kept
    /// and the count is raised as a notice. Archived subtask cards already hold their task as
    /// their parent and keep it. ParentId is already indexed.
    /// </para>
    /// <para>
    /// Down puts each parent back under the name it would have had: one in the same project as
    /// EpicId, one in another project as ProgramEpicId.
    /// </para>
    /// </remarks>
    public partial class OneParentColumn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                DECLARE both_set integer;
                BEGIN
                    SELECT count(*) INTO both_set FROM "Cards" WHERE "EpicId" IS NOT NULL AND "ProgramEpicId" IS NOT NULL;
                    IF both_set > 0 THEN
                        RAISE NOTICE '% card(s) had both an epic and a program epic. Each keeps its program epic as its parent.', both_set;
                    END IF;
                END $$;

                UPDATE "Cards" SET "ParentId" = "ProgramEpicId" WHERE "ProgramEpicId" IS NOT NULL AND "ParentId" IS NULL;
                UPDATE "Cards" SET "ParentId" = "EpicId" WHERE "EpicId" IS NOT NULL AND "ParentId" IS NULL;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_Cards_Cards_EpicId",
                table: "Cards");

            migrationBuilder.DropForeignKey(
                name: "FK_Cards_Cards_ProgramEpicId",
                table: "Cards");

            migrationBuilder.DropIndex(
                name: "IX_Cards_EpicId",
                table: "Cards");

            migrationBuilder.DropIndex(
                name: "IX_Cards_ProgramEpicId",
                table: "Cards");

            migrationBuilder.DropColumn(
                name: "EpicId",
                table: "Cards");

            migrationBuilder.DropColumn(
                name: "ProgramEpicId",
                table: "Cards");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "EpicId",
                table: "Cards",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ProgramEpicId",
                table: "Cards",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Cards_EpicId",
                table: "Cards",
                column: "EpicId");

            migrationBuilder.CreateIndex(
                name: "IX_Cards_ProgramEpicId",
                table: "Cards",
                column: "ProgramEpicId");

            migrationBuilder.AddForeignKey(
                name: "FK_Cards_Cards_EpicId",
                table: "Cards",
                column: "EpicId",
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

            // Archived subtasks were under a task by ParentId already, and stay so.
            migrationBuilder.Sql("""
                UPDATE "Cards" c
                SET "EpicId" = CASE WHEN p."ProjectId" = c."ProjectId" THEN p."Id" END,
                    "ProgramEpicId" = CASE WHEN p."ProjectId" <> c."ProjectId" THEN p."Id" END,
                    "ParentId" = NULL
                FROM "Cards" p
                WHERE p."Id" = c."ParentId" AND c."CardTypeId" <> 7;
                """);
        }
    }
}
