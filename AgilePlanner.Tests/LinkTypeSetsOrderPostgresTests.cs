using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;

namespace AgilePlanner.Tests;

/// <summary>
/// The migration that adds "Sets an order" turns it on for the built-ins that read as order and
/// leaves every other type off.
/// </summary>
public class LinkTypeSetsOrderPostgresTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_built_ins_that_read_as_order_set_one_and_relates_to_does_not()
    {
        Assert.SkipUnless(PostgresTestDatabase.Available, "AGP_TEST_POSTGRES is not set.");
        await using var database = PostgresTestDatabase.Create("agp_linkorder");
        await using var db = database.NewContext();
        await db.Database.MigrateAsync(Cancel);

        var types = await db.Set<LinkType>().OrderBy(t => t.Id).ToListAsync(Cancel);

        Assert.Equal(
            [(1L, "Blocks", true), (2L, "Enables", true), (3L, "Relates to", false), (4L, "Must be done before", true)],
            types.Where(t => t.IsBuiltIn).Select(t => (t.Id, t.ForwardLabel, t.SetsOrder)).ToList());
    }
}
