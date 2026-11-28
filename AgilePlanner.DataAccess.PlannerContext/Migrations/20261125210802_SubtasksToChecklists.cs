using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <summary>
    /// Turns every live subtask card into a line of its parent's checklist, and archives the
    /// subtask card (Specs/CardHierarchy.md, "Migration", step 1).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A subtask was a card used as a checklist line: its title, and whether it was closed. Those
    /// two carry over, in the order the subtasks were shown (by rank, then number), after any
    /// items the parent already has. Everything else a subtask card held (a description, an
    /// assignee, comments, links, points) stays on the card, which is archived rather than removed
    /// whatever the project's archive setting: a migration does not destroy data. The archive
    /// keeps each card's parent, so it still says where the card came from.
    /// </para>
    /// <para>
    /// The archiving is a plain UPDATE, so it is not in the audit trail. How many subtasks held
    /// more than a title and a state is raised as a notice, which the migration log shows.
    /// </para>
    /// <para>
    /// Down brings back each archived subtask whose line is still on its parent's checklist
    /// (matched by parent and title) and removes those lines. A line renamed since cannot be
    /// matched, and stays.
    /// </para>
    /// </remarks>
    public partial class SubtasksToChecklists : Migration
    {
        /// <summary>
        /// The built-in Subtask type's id, which is its CardType enum value.
        /// </summary>
        private const int SubtaskTypeId = 7;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($$"""
                DO $$
                DECLARE detailed integer;
                BEGIN
                    SELECT count(*) INTO detailed
                    FROM "Cards" s
                    WHERE s."CardTypeId" = {{SubtaskTypeId}} AND NOT s."IsDeleted"
                      AND (coalesce(s."Description", '') <> ''
                           OR s."AssignedUserId" IS NOT NULL
                           OR s."StoryPoints" IS NOT NULL
                           OR EXISTS (SELECT 1 FROM "CardComments" c WHERE c."CardId" = s."Id" AND NOT c."IsDeleted")
                           OR EXISTS (SELECT 1 FROM "CardLinks" l WHERE l."SourceCardId" = s."Id" OR l."TargetCardId" = s."Id"));
                    IF detailed > 0 THEN
                        RAISE NOTICE '% subtask card(s) held more than a title and a state. That detail stays on the archived card.', detailed;
                    END IF;
                END $$;
                """);

            migrationBuilder.Sql($$"""
                INSERT INTO "CardChecklistItems" ("CardId", "Title", "IsDone", "Position", "CompletedAt")
                SELECT s."ParentId",
                       left(btrim(s."Title"), 500),
                       s."State" = 'Closed',
                       (SELECT count(*) FROM "CardChecklistItems" e WHERE e."CardId" = s."ParentId")
                           + row_number() OVER (
                               PARTITION BY s."ParentId" ORDER BY s."SortOrder" NULLS LAST, s."Number") - 1,
                       CASE WHEN s."State" = 'Closed' THEN s."CompletedAt" END
                FROM "Cards" s
                JOIN "Cards" parent ON parent."Id" = s."ParentId"
                WHERE s."CardTypeId" = {{SubtaskTypeId}} AND NOT s."IsDeleted";
                """);

            migrationBuilder.Sql($$"""
                UPDATE "Cards"
                SET "IsDeleted" = true, "UpdatedAt" = now()
                WHERE "CardTypeId" = {{SubtaskTypeId}} AND NOT "IsDeleted";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($$"""
                UPDATE "Cards" s
                SET "IsDeleted" = false, "UpdatedAt" = now()
                WHERE s."CardTypeId" = {{SubtaskTypeId}} AND s."IsDeleted"
                  AND EXISTS (SELECT 1 FROM "CardChecklistItems" i
                              WHERE i."CardId" = s."ParentId" AND i."Title" = left(btrim(s."Title"), 500));
                """);

            migrationBuilder.Sql($$"""
                DELETE FROM "CardChecklistItems" i
                USING "Cards" s
                WHERE s."CardTypeId" = {{SubtaskTypeId}} AND NOT s."IsDeleted"
                  AND i."CardId" = s."ParentId" AND i."Title" = left(btrim(s."Title"), 500);
                """);
        }
    }
}
