using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;

namespace AgilePlanner.Tests;

/// <summary>
/// What a layout holds goes with it: a level deleted takes its columns, and a user deleted takes
/// their layouts (Specs/PlanningLayouts.md, "What a layout is").
/// </summary>
public class PlanningLayoutPostgresTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_deleted_level_takes_its_columns_and_a_deleted_user_their_layouts()
    {
        Assert.SkipUnless(PostgresTestDatabase.Available, "AGP_TEST_POSTGRES is not set.");
        await using var database = PostgresTestDatabase.Create("agp_layouts");
        await using var db = database.NewContext();
        await db.Database.MigrateAsync(Cancel);

        var user = new User { Id = Guid.NewGuid(), IdentityProviderId = "kc-1", Email = "a@example.test", Username = "a" };
        var level = new HierarchyLevel { Name = "Portfolio", PluralName = "Portfolios", Rank = 4 };
        db.Users.Add(user);
        db.HierarchyLevels.Add(level);
        await db.SaveChangesAsync(Cancel);
        var layout = new PlanningLayout
        {
            OwnerUserId = user.Id, Name = "Top down", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
            Columns =
            [
                new() { Position = 0, Kind = PlanningColumnKinds.Level, LevelId = level.Id },
                new() { Position = 1, Kind = PlanningColumnKinds.Level, LevelId = BuiltInHierarchyLevels.EpicId },
                new() { Position = 2, Kind = PlanningColumnKinds.Backlog },
            ],
        };
        db.PlanningLayouts.Add(layout);
        await db.SaveChangesAsync(Cancel);

        await db.HierarchyLevels.Where(l => l.Id == level.Id).ExecuteDeleteAsync(Cancel);
        Assert.Equal(
            [PlanningColumnKinds.Level, PlanningColumnKinds.Backlog],
            await db.PlanningLayoutColumns.Where(c => c.LayoutId == layout.Id).OrderBy(c => c.Position).Select(c => c.Kind).ToListAsync(Cancel));

        await db.Users.Where(u => u.Id == user.Id).ExecuteDeleteAsync(Cancel);
        Assert.False(await db.PlanningLayouts.AnyAsync(Cancel));
        Assert.False(await db.PlanningLayoutColumns.AnyAsync(Cancel));
    }
}
