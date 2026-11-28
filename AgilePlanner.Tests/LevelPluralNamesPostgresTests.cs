using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AgilePlanner.Tests;

/// <summary>
/// The upgrade to plural level names gives a seeded level its seeded plural, and calls a renamed or
/// added level by its name, so no level is headed by a plural that no longer fits it.
/// </summary>
public class LevelPluralNamesPostgresTests
{
    /// <summary>
    /// The migration before the one that adds plurals.
    /// </summary>
    private const string BeforePlurals = "20261126011831_ProjectHiddenCardTypes";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Seeded_levels_take_their_plural_and_the_rest_are_called_by_their_name()
    {
        Assert.SkipUnless(PostgresTestDatabase.Available, "AGP_TEST_POSTGRES is not set.");
        await using var database = PostgresTestDatabase.Create("agp_plurals");
        await using var db = database.NewContext();
        var migrator = db.GetInfrastructure().GetRequiredService<IMigrator>();
        await migrator.MigrateAsync(BeforePlurals, Cancel);

        // An admin renamed Epic, and added a level, before plurals existed. The model has columns
        // these rows lack, so written as SQL.
        await db.Database.ExecuteSqlRawAsync("""
            UPDATE "HierarchyLevels" SET "Name" = 'Theme', "NameKey" = NULL WHERE "Id" = 3;
            INSERT INTO "HierarchyLevels" ("Id", "Name", "NameKey", "Rank") VALUES (100, 'Portfolio', NULL, 4);
            """, Cancel);

        await migrator.MigrateAsync(cancellationToken: Cancel);

        await using var after = database.NewContext();
        var levels = await after.HierarchyLevels.ToDictionaryAsync(l => l.Id, Cancel);
        foreach (var seed in BuiltInHierarchyLevels.All.Where(l => l.Id != BuiltInHierarchyLevels.EpicId))
        {
            Assert.Equal((seed.PluralName, seed.PluralNameKey), (levels[seed.Id].PluralName, levels[seed.Id].PluralNameKey));
        }
        Assert.Equal(("Theme", (string?)null), (levels[BuiltInHierarchyLevels.EpicId].PluralName, levels[BuiltInHierarchyLevels.EpicId].PluralNameKey));
        Assert.Equal(("Portfolio", (string?)null), (levels[100].PluralName, levels[100].PluralNameKey));
    }
}
