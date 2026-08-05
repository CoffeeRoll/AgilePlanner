using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <inheritdoc />
    public partial class CardTypeDefinitions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1) The definition table. Built-ins are seeded with fixed ids equal to their old
            //    CardType enum value, so the existing Cards.Type ints map 1:1 with no data change.
            migrationBuilder.CreateTable(
                name: "CardTypeDefinitions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProjectId = table.Column<long>(type: "bigint", nullable: true),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Color = table.Column<string>(type: "text", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    IsBuiltIn = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    Schedulable = table.Column<bool>(type: "boolean", nullable: false),
                    TimelineMarker = table.Column<bool>(type: "boolean", nullable: false),
                    CanContainChildren = table.Column<bool>(type: "boolean", nullable: false),
                    RollUpCompletion = table.Column<bool>(type: "boolean", nullable: false),
                    Level = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardTypeDefinitions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CardTypeDefinitions_ProjectId",
                table: "CardTypeDefinitions",
                column: "ProjectId");

            // 2) Seed the eight built-ins — keep in sync with BuiltInCardTypes. Kind: 0=WorkItem,
            //    1=Container, 2=Marker. Ids equal the CardType enum values.
            migrationBuilder.InsertData(
                table: "CardTypeDefinitions",
                columns: new[] { "Id", "ProjectId", "Name", "Color", "Kind", "IsBuiltIn", "SortOrder", "Schedulable", "TimelineMarker", "CanContainChildren", "RollUpCompletion", "Level" },
                values: new object[,]
                {
                    { 0L, null, "Task", "#5C6BC0", 0, true, 0, true, false, true, false, 10 },
                    { 1L, null, "Bug", "#C62828", 0, true, 1, true, false, false, false, 10 },
                    { 2L, null, "Story", "#2E7D32", 0, true, 2, true, false, false, false, 10 },
                    { 3L, null, "Epic", "#1B6EC2", 1, true, 3, false, false, true, true, 20 },
                    { 4L, null, "Feature", "#0288D1", 0, true, 4, true, false, false, false, 10 },
                    { 5L, null, "Program Epic", "#7E57C2", 1, true, 5, false, false, true, true, 30 },
                    { 6L, null, "Milestone", "#00897B", 2, true, 6, false, true, false, false, null },
                    { 7L, null, "Subtask", "#78909C", 0, true, 7, false, false, false, false, 5 },
                });

            // 3) Explicit inserts don't advance an identity-by-default sequence, so start custom
            //    types well past the built-ins to avoid colliding with ids 0..7.
            migrationBuilder.Sql(
                @"SELECT setval(pg_get_serial_sequence('""CardTypeDefinitions""', 'Id'), 1000, false);");

            // 4) Repoint Cards.Type (int enum) -> Cards.CardTypeId (bigint FK). Rename + widen
            //    preserves every existing value, which now references a seeded built-in row.
            migrationBuilder.RenameColumn(name: "Type", table: "Cards", newName: "CardTypeId");
            migrationBuilder.AlterColumn<long>(
                name: "CardTypeId", table: "Cards", type: "bigint", nullable: false,
                oldClrType: typeof(int), oldType: "integer");

            // 5) Re-key WorkflowStates from the enum to the same type id, likewise value-preserving.
            migrationBuilder.RenameColumn(name: "CardType", table: "WorkflowStates", newName: "CardTypeId");
            migrationBuilder.AlterColumn<long>(
                name: "CardTypeId", table: "WorkflowStates", type: "bigint", nullable: false,
                oldClrType: typeof(int), oldType: "integer");

            // 6) The FK last, once every card's CardTypeId has a referent.
            migrationBuilder.CreateIndex(
                name: "IX_Cards_CardTypeId",
                table: "Cards",
                column: "CardTypeId");

            migrationBuilder.AddForeignKey(
                name: "FK_Cards_CardTypeDefinitions_CardTypeId",
                table: "Cards",
                column: "CardTypeId",
                principalTable: "CardTypeDefinitions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Cards_CardTypeDefinitions_CardTypeId",
                table: "Cards");

            migrationBuilder.DropIndex(
                name: "IX_Cards_CardTypeId",
                table: "Cards");

            // Narrow back to the int enum column (custom type ids beyond the enum would be lost —
            // this migration is forward-only in practice).
            migrationBuilder.AlterColumn<int>(
                name: "CardTypeId", table: "Cards", type: "integer", nullable: false,
                oldClrType: typeof(long), oldType: "bigint");
            migrationBuilder.RenameColumn(name: "CardTypeId", table: "Cards", newName: "Type");

            migrationBuilder.AlterColumn<int>(
                name: "CardTypeId", table: "WorkflowStates", type: "integer", nullable: false,
                oldClrType: typeof(long), oldType: "bigint");
            migrationBuilder.RenameColumn(name: "CardTypeId", table: "WorkflowStates", newName: "CardType");

            migrationBuilder.DropTable(
                name: "CardTypeDefinitions");
        }
    }
}
