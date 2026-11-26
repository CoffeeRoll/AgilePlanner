using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.Dtos.Planner;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// A rank names one place in the ladder, and PostgreSQL holds two levels to that with a unique
/// index. Making room for a new level moves the ranks above it up one at a time, highest first, so
/// none ever meets a rank still taken.
/// </summary>
public class HierarchyLevelPostgresTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_level_added_low_in_the_ladder_moves_every_level_above_it_up()
    {
        Assert.SkipUnless(PostgresTestDatabase.Available, "AGP_TEST_POSTGRES is not set.");
        await using var database = PostgresTestDatabase.Create("agp_ladder");
        await using (var setup = database.NewContext())
        {
            await setup.Database.MigrateAsync(Cancel);
        }

        await using (var request = database.NewRetryingContext())
        {
            var service = new HierarchyLevelService(
                new CardTypeDefinitionRepository(request), new PlannerTransaction(request), TestMapper.Instance,
                NullLogger<HierarchyLevelService>.Instance);
            await service.AddAsync(new UpsertHierarchyLevelDto { Name = "Slice", Rank = 1 });
        }

        await using var check = database.NewContext();
        var ladder = await check.HierarchyLevels.OrderBy(l => l.Rank).Select(l => l.Name).ToListAsync(Cancel);
        Assert.Equal(["Work", "Slice", "Feature", "Epic", "Program Epic"], ladder);
    }
}
