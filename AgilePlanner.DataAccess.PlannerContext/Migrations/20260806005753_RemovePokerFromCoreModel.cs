using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <summary>
    /// Removes planning poker from CORE (Specs/PlanningPoker.md). Two distinct jobs:
    ///
    /// <para><b>1. The poker TABLES are left alone - deliberately.</b> EF scaffolded
    /// <c>DropTable("PokerVotes"/"PokerSessions")</c> because the entities left core's model; that
    /// was replaced with nothing, because the AgilePlanner.Plugins.PlanningPoker plugin's baseline
    /// migration ADOPTS those tables into its own schema (<c>SET SCHEMA</c>) or creates them fresh.
    /// Whatever state this migration meets is correct to leave untouched: already-adopted (tables
    /// moved), not-yet-adopted (tables still hold live rooms the plugin will adopt), or fresh
    /// (history just created them for adoption). Dropping them here would destroy in-flight rooms.</para>
    ///
    /// <para><b>2. <c>Project.EnablePoker</c> is retired</b> in favour of the generic per-project
    /// plugin switch (<c>Project.DisabledPlugins</c>, which <c>PluginGate</c> already honours), so
    /// core carries no poker-shaped column. Projects that had poker turned off get "Planning poker"
    /// appended to their disabled-plugins list first, so the user-visible setting survives the move
    /// - it just lives under Plugins now instead of Features. The transform is idempotent (it skips
    /// projects already listing the plugin) and runs BEFORE the column is dropped.</para>
    /// </summary>
    public partial class RemovePokerFromCoreModel : Migration
    {
        /// <summary>
        /// Must match <c>PlanningPokerPlugin.PluginName</c> - the plugin's display name is
        /// the key <c>PluginGate</c> matches against <c>DisabledPlugins</c>.
        /// </summary>
        private const string PluginName = "Planning poker";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Carry the old feature flag over to the generic plugin switch, then drop it.
            migrationBuilder.Sql($"""
                UPDATE "Projects" p
                SET "DisabledPlugins" =
                    CASE WHEN coalesce(btrim(p."DisabledPlugins"), '') = '' THEN '{PluginName}'
                         ELSE p."DisabledPlugins" || ',{PluginName}' END
                WHERE p."EnablePoker" = false
                  AND NOT EXISTS (
                      SELECT 1
                      FROM regexp_split_to_table(coalesce(p."DisabledPlugins", ''), ',') AS part
                      WHERE lower(btrim(part)) = lower('{PluginName}')
                  );
                """);

            migrationBuilder.DropColumn(
                name: "EnablePoker",
                table: "Projects");

            // NOTE: no DropTable for PokerSessions / PokerVotes - see the class summary.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "EnablePoker",
                table: "Projects",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            // Restore the flag from the plugin switch, and take the entry back out of the list.
            migrationBuilder.Sql($"""
                UPDATE "Projects" p
                SET "EnablePoker" = false
                WHERE EXISTS (
                    SELECT 1
                    FROM regexp_split_to_table(coalesce(p."DisabledPlugins", ''), ',') AS part
                    WHERE lower(btrim(part)) = lower('{PluginName}')
                );

                UPDATE "Projects" p
                SET "DisabledPlugins" = coalesce((
                    SELECT string_agg(btrim(part), ',')
                    FROM regexp_split_to_table(coalesce(p."DisabledPlugins", ''), ',') AS part
                    WHERE btrim(part) <> '' AND lower(btrim(part)) <> lower('{PluginName}')
                ), '');
                """);

            // The poker tables are not recreated here: they live in (or will be adopted by) the
            // plugin's schema, and re-adding them to core's model is a code change, not a DB one.
        }
    }
}
