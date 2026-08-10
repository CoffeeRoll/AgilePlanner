using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <summary>
    /// Drops Cards.CustomFields, which was never used.
    /// </summary>
    /// <remarks>
    /// Present since the initial migration and never read or written: no service, controller,
    /// DTO or frontend reference, and no commit in the repository's history ever assigned it.
    /// The column is therefore NULL in every row of every deployment, so this drops no data.
    ///
    /// Per-card plugin data lives in PluginState, which is the mechanism that actually shipped
    /// for this, namespaced per contributor and written through CardService.
    /// </remarks>
    public partial class RemoveUnusedCardCustomFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CustomFields",
                table: "Cards");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<JsonDocument>(
                name: "CustomFields",
                table: "Cards",
                type: "jsonb",
                nullable: true);
        }
    }
}
