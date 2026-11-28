using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <summary>
    /// Puts every card type on a level of the hierarchy, and moves what a type does from flags
    /// that described it to settings that say it (Specs/CardHierarchy.md, "Migration", step 2).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The four seeded levels are Work (rank 0), Feature (1), Epic (2) and Program Epic (3). A type
    /// that was a work item goes on Work. A container goes on Epic, or on Program Epic when its old
    /// level was 30, which is where each sat before. A marker goes on none. Kind, Schedulable,
    /// CanContainChildren and Level are then derived from the level, so they are dropped rather
    /// than kept beside it to disagree.
    /// </para>
    /// <para>
    /// The built-ins gain translation keys, their scope (Program Epic in programs only, Milestone
    /// in both) and the program epic's date rule and allowed children, which were all code before.
    /// The work-item Feature (id 4) is retired and renamed "Feature (work item)": its cards keep
    /// it, with their sprints, boards and history. A Feature container is seeded beside it as id
    /// 8, on the Feature level, plannable. The Subtask type is retired: its cards are archived.
    /// </para>
    /// <para>
    /// Down puts the old columns back from the levels. A card of the Feature container goes back to
    /// the work-item Feature, and the container and its workflow states are removed with it.
    /// </para>
    /// </remarks>
    public partial class CardTypeLevels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "HierarchyLevels",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "text", nullable: false),
                    NameKey = table.Column<string>(type: "text", nullable: true),
                    Rank = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HierarchyLevels", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HierarchyLevels_Rank",
                table: "HierarchyLevels",
                column: "Rank",
                unique: true);

            migrationBuilder.InsertData(
                table: "HierarchyLevels",
                columns: new[] { "Id", "Name", "NameKey", "Rank" },
                values: new object[,]
                {
                    { 1L, "Work", "cards.levels.work", 0 },
                    { 2L, "Feature", "cards.levels.feature", 1 },
                    { 3L, "Epic", "cards.levels.epic", 2 },
                    { 4L, "Program Epic", "cards.levels.programEpic", 3 },
                });

            // Explicit ids do not advance an identity sequence; start levels added later past them.
            migrationBuilder.Sql(
                @"SELECT setval(pg_get_serial_sequence('""HierarchyLevels""', 'Id'), 100, false);");

            migrationBuilder.AddColumn<long>(name: "LevelId", table: "CardTypeDefinitions", type: "bigint", nullable: true);
            migrationBuilder.AddColumn<string>(name: "NameKey", table: "CardTypeDefinitions", type: "text", nullable: true);
            migrationBuilder.AddColumn<int>(name: "Scope", table: "CardTypeDefinitions", type: "integer", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<bool>(name: "Plannable", table: "CardTypeDefinitions", type: "boolean", nullable: false, defaultValue: false);
            migrationBuilder.AddColumn<bool>(name: "ChildrenWithinDates", table: "CardTypeDefinitions", type: "boolean", nullable: false, defaultValue: false);
            migrationBuilder.AddColumn<bool>(name: "IsRetired", table: "CardTypeDefinitions", type: "boolean", nullable: false, defaultValue: false);

            // Kind was 0 work item, 1 container, 2 marker.
            migrationBuilder.Sql("""
                UPDATE "CardTypeDefinitions"
                SET "LevelId" = CASE "Kind"
                        WHEN 0 THEN 1
                        WHEN 1 THEN CASE WHEN "Level" >= 30 THEN 4 ELSE 3 END
                        ELSE NULL END,
                    "TimelineMarker" = "TimelineMarker" OR "Kind" = 2;
                """);

            migrationBuilder.Sql("""
                UPDATE "CardTypeDefinitions" SET "NameKey" = 'cards.types.task', "SortOrder" = 0 WHERE "Id" = 0;
                UPDATE "CardTypeDefinitions" SET "NameKey" = 'cards.types.bug', "SortOrder" = 1 WHERE "Id" = 1;
                UPDATE "CardTypeDefinitions" SET "NameKey" = 'cards.types.story', "SortOrder" = 2 WHERE "Id" = 2;
                UPDATE "CardTypeDefinitions" SET "NameKey" = 'cards.types.epic', "SortOrder" = 4 WHERE "Id" = 3;
                UPDATE "CardTypeDefinitions"
                SET "Name" = 'Feature (work item)', "NameKey" = 'cards.types.featureWorkItem', "SortOrder" = 7, "IsRetired" = true
                WHERE "Id" = 4;
                UPDATE "CardTypeDefinitions"
                SET "NameKey" = 'cards.types.programEpic', "SortOrder" = 5, "Scope" = 1, "ChildrenWithinDates" = true
                WHERE "Id" = 5;
                UPDATE "CardTypeDefinitions" SET "NameKey" = 'cards.types.milestone', "SortOrder" = 6, "Scope" = 2 WHERE "Id" = 6;
                UPDATE "CardTypeDefinitions" SET "NameKey" = 'cards.types.subtask', "SortOrder" = 8, "IsRetired" = true WHERE "Id" = 7;
                """);

            // SQL rather than InsertData: the columns about to be dropped still need a value here,
            // and this migration's model no longer has them.
            migrationBuilder.Sql("""
                INSERT INTO "CardTypeDefinitions"
                    ("Id", "ProjectId", "Name", "NameKey", "Color", "IsBuiltIn", "SortOrder", "LevelId",
                     "TimelineMarker", "Scope", "Plannable", "RollUpCompletion", "ChildrenWithinDates",
                     "ChecklistBlocksClose", "IsRetired", "Kind", "Schedulable", "CanContainChildren")
                VALUES
                    (8, NULL, 'Feature', 'cards.types.feature', '#F57C00', true, 3, 2,
                     false, 0, true, true, false,
                     false, false, 1, false, true);
                """);

            migrationBuilder.DropColumn(name: "Level", table: "CardTypeDefinitions");
            migrationBuilder.DropColumn(name: "Kind", table: "CardTypeDefinitions");
            migrationBuilder.DropColumn(name: "Schedulable", table: "CardTypeDefinitions");
            migrationBuilder.DropColumn(name: "CanContainChildren", table: "CardTypeDefinitions");

            migrationBuilder.CreateIndex(
                name: "IX_CardTypeDefinitions_LevelId",
                table: "CardTypeDefinitions",
                column: "LevelId");

            migrationBuilder.AddForeignKey(
                name: "FK_CardTypeDefinitions_HierarchyLevels_LevelId",
                table: "CardTypeDefinitions",
                column: "LevelId",
                principalTable: "HierarchyLevels",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.CreateTable(
                name: "CardTypeAllowedChildren",
                columns: table => new
                {
                    ParentTypeId = table.Column<long>(type: "bigint", nullable: false),
                    ChildTypeId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardTypeAllowedChildren", x => new { x.ParentTypeId, x.ChildTypeId });
                    table.ForeignKey(
                        name: "FK_CardTypeAllowedChildren_CardTypeDefinitions_ChildTypeId",
                        column: x => x.ChildTypeId,
                        principalTable: "CardTypeDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CardTypeAllowedChildren_CardTypeDefinitions_ParentTypeId",
                        column: x => x.ParentTypeId,
                        principalTable: "CardTypeDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CardTypeAllowedChildren_ChildTypeId",
                table: "CardTypeAllowedChildren",
                column: "ChildTypeId");

            // A program epic holds epics of child projects and program epics of child programs.
            migrationBuilder.InsertData(
                table: "CardTypeAllowedChildren",
                columns: new[] { "ParentTypeId", "ChildTypeId" },
                values: new object[,]
                {
                    { 5L, 3L },
                    { 5L, 5L },
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "CardTypeAllowedChildren");

            migrationBuilder.AddColumn<int>(name: "Level", table: "CardTypeDefinitions", type: "integer", nullable: true);
            migrationBuilder.AddColumn<int>(name: "Kind", table: "CardTypeDefinitions", type: "integer", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<bool>(name: "Schedulable", table: "CardTypeDefinitions", type: "boolean", nullable: false, defaultValue: false);
            migrationBuilder.AddColumn<bool>(name: "CanContainChildren", table: "CardTypeDefinitions", type: "boolean", nullable: false, defaultValue: false);

            migrationBuilder.Sql("""
                UPDATE "Cards" SET "CardTypeId" = 4 WHERE "CardTypeId" = 8;
                DELETE FROM "WorkflowStates" WHERE "CardTypeId" = 8;
                DELETE FROM "CardTypeDefinitions" WHERE "Id" = 8;

                UPDATE "CardTypeDefinitions" t
                SET "Kind" = CASE WHEN t."TimelineMarker" OR t."LevelId" IS NULL THEN 2 WHEN l."Rank" = 0 THEN 0 ELSE 1 END,
                    "Level" = CASE WHEN t."TimelineMarker" OR t."LevelId" IS NULL THEN NULL
                                   WHEN t."Id" = 7 THEN 5
                                   WHEN l."Rank" = 0 THEN 10
                                   WHEN l."Rank" >= 3 THEN 30
                                   ELSE 20 END
                FROM "HierarchyLevels" l
                WHERE l."Id" = t."LevelId";

                UPDATE "CardTypeDefinitions" SET "Kind" = 2 WHERE "LevelId" IS NULL;
                UPDATE "CardTypeDefinitions"
                SET "Schedulable" = ("Kind" = 0 AND "Id" <> 7),
                    "CanContainChildren" = ("Kind" = 1 OR "Id" = 0);
                UPDATE "CardTypeDefinitions" SET "Name" = 'Feature' WHERE "Id" = 4;
                """);

            migrationBuilder.DropForeignKey(name: "FK_CardTypeDefinitions_HierarchyLevels_LevelId", table: "CardTypeDefinitions");
            migrationBuilder.DropIndex(name: "IX_CardTypeDefinitions_LevelId", table: "CardTypeDefinitions");
            migrationBuilder.DropTable(name: "HierarchyLevels");

            migrationBuilder.DropColumn(name: "LevelId", table: "CardTypeDefinitions");
            migrationBuilder.DropColumn(name: "NameKey", table: "CardTypeDefinitions");
            migrationBuilder.DropColumn(name: "Scope", table: "CardTypeDefinitions");
            migrationBuilder.DropColumn(name: "Plannable", table: "CardTypeDefinitions");
            migrationBuilder.DropColumn(name: "ChildrenWithinDates", table: "CardTypeDefinitions");
            migrationBuilder.DropColumn(name: "IsRetired", table: "CardTypeDefinitions");
        }
    }
}
