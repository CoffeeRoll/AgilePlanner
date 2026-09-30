using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <inheritdoc />
    public partial class ProjectScopedBanners : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Banners_IsActive_SortOrder",
                table: "Banners");

            migrationBuilder.AddColumn<long>(
                name: "ProjectId",
                table: "Banners",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Banners_ProjectId_IsActive_SortOrder",
                table: "Banners",
                columns: new[] { "ProjectId", "IsActive", "SortOrder" });

            migrationBuilder.AddForeignKey(
                name: "FK_Banners_Projects_ProjectId",
                table: "Banners",
                column: "ProjectId",
                principalTable: "Projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Banners_Projects_ProjectId",
                table: "Banners");

            migrationBuilder.DropIndex(
                name: "IX_Banners_ProjectId_IsActive_SortOrder",
                table: "Banners");

            migrationBuilder.DropColumn(
                name: "ProjectId",
                table: "Banners");

            migrationBuilder.CreateIndex(
                name: "IX_Banners_IsActive_SortOrder",
                table: "Banners",
                columns: new[] { "IsActive", "SortOrder" });
        }
    }
}
