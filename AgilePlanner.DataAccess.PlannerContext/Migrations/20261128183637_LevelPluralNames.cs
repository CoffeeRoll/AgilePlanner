using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgilePlanner.DataAccess.PlannerContext.Migrations
{
    /// <summary>
    /// Gives each level a plural for headings and navigation. A seeded level still shown by its
    /// seeded name gets the seeded plural and its translation key; a level renamed, or added later,
    /// is called by its name until a system admin gives it a plural.
    /// </summary>
    public partial class LevelPluralNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PluralName",
                table: "HierarchyLevels",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "PluralNameKey",
                table: "HierarchyLevels",
                type: "text",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE "HierarchyLevels" SET "PluralName" = seed.plural, "PluralNameKey" = seed.plural_key
                FROM (VALUES
                    ('cards.levels.work', 'Work', 'cards.levelPlurals.work'),
                    ('cards.levels.feature', 'Features', 'cards.levelPlurals.feature'),
                    ('cards.levels.epic', 'Epics', 'cards.levelPlurals.epic'),
                    ('cards.levels.programEpic', 'Program Epics', 'cards.levelPlurals.programEpic')
                ) AS seed(name_key, plural, plural_key)
                WHERE "HierarchyLevels"."NameKey" = seed.name_key;

                UPDATE "HierarchyLevels" SET "PluralName" = "Name" WHERE "PluralName" = '';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PluralName",
                table: "HierarchyLevels");

            migrationBuilder.DropColumn(
                name: "PluralNameKey",
                table: "HierarchyLevels");
        }
    }
}
