using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <summary>
    /// Removes the Pipeline / PipelineStageTemplate entities from CORE'S MODEL only — deliberately a
    /// database NO-OP. The Pipelines feature moved into the AgilePlanner.Plugins.Pipelines plugin
    /// (Specs/PluginArchitecture.md), whose own baseline migration ADOPTS the tables into the
    /// plugin's schema (SET SCHEMA) or creates them fresh. Whatever state this migration meets is
    /// correct to leave untouched:
    ///  - already-adopted database: the public tables are gone (moved, with data) — nothing to do;
    ///  - not-yet-adopted database: the public tables still hold data the plugin will adopt —
    ///    dropping them here would destroy it;
    ///  - fresh database: the historical migrations above just created the empty public tables,
    ///    and the plugin adopts them on first API start.
    /// The EF-scaffolded body (DropTable both tables) was replaced for exactly that reason.
    /// </summary>
    public partial class RemovePipelinesFromCoreModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Intentionally empty — see the class summary.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Intentionally empty — the tables live in (or will be adopted by) the plugin's schema;
            // re-adding them to core's model is a code change, not a database operation.
        }
    }
}
