using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AgilePlanner.Tests;

/// <summary>
/// The upgrade to levels puts every type where it sat before: work on Work, a container on Epic or
/// Program Epic by its old level, a marker on none. And it seeds the Feature container beside the
/// work-item Feature it retires.
/// </summary>
public class CardTypeLevelsPostgresTests
{
    /// <summary>
    /// The migration before the one that adds the levels.
    /// </summary>
    private const string BeforeLevels = "20261125210802_SubtasksToChecklists";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_type_lands_on_the_level_it_sat_at_and_the_built_ins_take_their_settings()
    {
        Assert.SkipUnless(PostgresTestDatabase.Available, "AGP_TEST_POSTGRES is not set.");
        await using var database = PostgresTestDatabase.Create("agp_levels");
        await using var db = database.NewContext();
        var migrator = db.GetInfrastructure().GetRequiredService<IMigrator>();
        await migrator.MigrateAsync(BeforeLevels, Cancel);

        db.Projects.Add(new Project { Id = 1, Name = "P1", Key = "P1", CreatedByName = "admin" });
        await PostgresTestDatabase.SaveIntoOlderTablesAsync(db, Cancel);

        // The old columns, which the model no longer has, so written as SQL. Kind was 0 work item,
        // 1 container, 2 marker.
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO "CardTypeDefinitions"
                ("Id", "ProjectId", "Name", "Color", "Kind", "IsBuiltIn", "SortOrder", "Schedulable",
                 "TimelineMarker", "CanContainChildren", "RollUpCompletion", "Level", "ChecklistBlocksClose")
            VALUES
                (1000, 1, 'Spike', '#111111', 0, false, 0, true, false, false, false, 10, false),
                (1001, 1, 'Initiative', '#222222', 1, false, 0, false, false, true, true, 20, false),
                (1002, 1, 'Portfolio', '#333333', 1, false, 0, false, false, true, true, 30, false),
                (1003, 1, 'Launch', '#444444', 2, false, 0, false, true, false, false, NULL, false);
            """, Cancel);

        await migrator.MigrateAsync(cancellationToken: Cancel);

        await using var after = database.NewContext();
        var types = await after.CardTypeDefinitions.ToDictionaryAsync(t => t.Id, Cancel);
        Assert.Equal(HierarchyLevel.WorkId, types[1000].LevelId);
        Assert.Equal(BuiltInHierarchyLevels.EpicId, types[1001].LevelId);
        Assert.Equal(BuiltInHierarchyLevels.ProgramEpicId, types[1002].LevelId);
        Assert.Null(types[1003].LevelId);
        Assert.True(types[1003].TimelineMarker);

        // The built-ins, as the seed in code says.
        foreach (var seed in BuiltInCardTypes.Rows)
        {
            var row = types[seed.Id];
            Assert.Equal((seed.Name, seed.NameKey, seed.LevelId, seed.Scope, seed.IsRetired, seed.Plannable, seed.ChildrenWithinDates),
                (row.Name, row.NameKey, row.LevelId, row.Scope, row.IsRetired, row.Plannable, row.ChildrenWithinDates));
        }
        Assert.Equal(
            BuiltInHierarchyLevels.All.Select(l => (l.Id, l.Name, l.Rank)),
            (await after.HierarchyLevels.OrderBy(l => l.Rank).ToListAsync(Cancel)).Select(l => (l.Id, l.Name, l.Rank)));
        Assert.Equal(
            BuiltInCardTypes.AllowedChildren.Select(a => (a.ParentTypeId, a.ChildTypeId)).Order(),
            (await after.CardTypeAllowedChildren.ToListAsync(Cancel)).Select(a => (a.ParentTypeId, a.ChildTypeId)).Order());
    }
}
