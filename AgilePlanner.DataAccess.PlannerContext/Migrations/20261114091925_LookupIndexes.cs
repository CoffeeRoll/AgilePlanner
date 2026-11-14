using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <inheritdoc />
    public partial class LookupIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_WorkflowStates_ProjectId_CardTypeId",
                table: "WorkflowStates",
                columns: new[] { "ProjectId", "CardTypeId" });

            migrationBuilder.CreateIndex(
                name: "IX_Swimlanes_BoardId",
                table: "Swimlanes",
                column: "BoardId");

            migrationBuilder.CreateIndex(
                name: "IX_SprintScopeEvents_SprintId",
                table: "SprintScopeEvents",
                column: "SprintId");

            migrationBuilder.CreateIndex(
                name: "IX_Sprints_ProjectId",
                table: "Sprints",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_Columns_BoardId",
                table: "Columns",
                column: "BoardId");

            migrationBuilder.CreateIndex(
                name: "IX_Cards_AssignedUserId",
                table: "Cards",
                column: "AssignedUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Cards_BoardId",
                table: "Cards",
                column: "BoardId");

            migrationBuilder.CreateIndex(
                name: "IX_Cards_ColumnId_SwimlaneId",
                table: "Cards",
                columns: new[] { "ColumnId", "SwimlaneId" });

            migrationBuilder.CreateIndex(
                name: "IX_Cards_EpicId",
                table: "Cards",
                column: "EpicId");

            migrationBuilder.CreateIndex(
                name: "IX_Cards_ParentId",
                table: "Cards",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_Cards_ProgramEpicId",
                table: "Cards",
                column: "ProgramEpicId");

            migrationBuilder.CreateIndex(
                name: "IX_Cards_ProjectId_Number",
                table: "Cards",
                columns: new[] { "ProjectId", "Number" });

            migrationBuilder.CreateIndex(
                name: "IX_Cards_SprintId",
                table: "Cards",
                column: "SprintId");

            migrationBuilder.CreateIndex(
                name: "IX_CardLinks_SourceCardId",
                table: "CardLinks",
                column: "SourceCardId");

            migrationBuilder.CreateIndex(
                name: "IX_CardLinks_TargetCardId",
                table: "CardLinks",
                column: "TargetCardId");

            migrationBuilder.CreateIndex(
                name: "IX_CardComments_CardId",
                table: "CardComments",
                column: "CardId");

            migrationBuilder.CreateIndex(
                name: "IX_AuditEntries_EntityName_EntityId",
                table: "AuditEntries",
                columns: new[] { "EntityName", "EntityId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_WorkflowStates_ProjectId_CardTypeId",
                table: "WorkflowStates");

            migrationBuilder.DropIndex(
                name: "IX_Swimlanes_BoardId",
                table: "Swimlanes");

            migrationBuilder.DropIndex(
                name: "IX_SprintScopeEvents_SprintId",
                table: "SprintScopeEvents");

            migrationBuilder.DropIndex(
                name: "IX_Sprints_ProjectId",
                table: "Sprints");

            migrationBuilder.DropIndex(
                name: "IX_Columns_BoardId",
                table: "Columns");

            migrationBuilder.DropIndex(
                name: "IX_Cards_AssignedUserId",
                table: "Cards");

            migrationBuilder.DropIndex(
                name: "IX_Cards_BoardId",
                table: "Cards");

            migrationBuilder.DropIndex(
                name: "IX_Cards_ColumnId_SwimlaneId",
                table: "Cards");

            migrationBuilder.DropIndex(
                name: "IX_Cards_EpicId",
                table: "Cards");

            migrationBuilder.DropIndex(
                name: "IX_Cards_ParentId",
                table: "Cards");

            migrationBuilder.DropIndex(
                name: "IX_Cards_ProgramEpicId",
                table: "Cards");

            migrationBuilder.DropIndex(
                name: "IX_Cards_ProjectId_Number",
                table: "Cards");

            migrationBuilder.DropIndex(
                name: "IX_Cards_SprintId",
                table: "Cards");

            migrationBuilder.DropIndex(
                name: "IX_CardLinks_SourceCardId",
                table: "CardLinks");

            migrationBuilder.DropIndex(
                name: "IX_CardLinks_TargetCardId",
                table: "CardLinks");

            migrationBuilder.DropIndex(
                name: "IX_CardComments_CardId",
                table: "CardComments");

            migrationBuilder.DropIndex(
                name: "IX_AuditEntries_EntityName_EntityId",
                table: "AuditEntries");
        }
    }
}
