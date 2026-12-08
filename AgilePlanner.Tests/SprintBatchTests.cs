using AgilePlanner.ApiService.Controllers;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// Creating several sprints at once, for the Sprints page's "Plan several..."
/// (Specs/SprintAndContainerPages.md section 2).
/// </summary>
/// <remarks>
/// The in-memory provider has no transactions, so "all or none" is <see cref="PlannerTransaction"/>'s
/// to prove, not these. These pin what the batch adds on top of one sprint: the order, and the
/// requests it refuses before anything is written.
/// </remarks>
public class SprintBatchTests : IDisposable
{
    private const long ProjectId = 1;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    private SprintService NewService() => new(
        new SprintRepository(_db),
        new CardRepository(_db),
        new SprintScopeEventRepository(_db),
        CardServiceHarness.Changes(_db),
        new PlannerTransaction(_db),
        new EntityLifecycle([], new PluginGate(_db), NullLogger<EntityLifecycle>.Instance),
        new ChangeOrigin(_db),
        TestMapper.Instance,
        NullLogger<SprintService>.Instance);

    private static CreateSprintDto Planned(string name, DateTime start, long projectId = ProjectId) => new()
    {
        ProjectId = projectId,
        Name = name,
        StartDate = start,
        EndDate = start.AddDays(13),
    };

    [Fact]
    public async Task Every_sprint_is_created_planned_in_the_order_given()
    {
        var first = new DateTime(2027, 3, 19, 0, 0, 0, DateTimeKind.Utc);

        var created = await NewService().AddManyAsync(
            [Planned("Sprint 28", first), Planned("Sprint 29", first.AddDays(14)), Planned("Sprint 30", first.AddDays(28))],
            "alice");

        Assert.Equal(["Sprint 28", "Sprint 29", "Sprint 30"], created.Select(s => s.Name));
        var stored = _db.Set<Sprint>().OrderBy(s => s.Id).ToList();
        Assert.Equal(["Sprint 28", "Sprint 29", "Sprint 30"], stored.Select(s => s.Name));
        Assert.All(stored, s =>
        {
            Assert.Equal(SprintStatus.Planned, s.Status);
            Assert.False(s.IsActive);
            Assert.Equal("alice", s.CreatedByName);
        });
        Assert.Equal(first.AddDays(14), stored[1].StartDate);
    }

    private static SprintsController Controller() => new(null!, null!, null!)
    {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
    };

    private static void AssertRefused(IActionResult result, string code)
    {
        var refused = Assert.IsAssignableFrom<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, refused.StatusCode);
        Assert.Equal(code, Assert.IsAssignableFrom<ProblemDetails>(refused.Value).Extensions["code"]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(SprintsController.MaxBatch + 1)]
    public async Task A_batch_of_none_or_too_many_is_refused(int count)
    {
        var start = new DateTime(2027, 3, 19, 0, 0, 0, DateTimeKind.Utc);
        var dtos = Enumerable.Range(0, count).Select(i => Planned($"Sprint {i}", start.AddDays(14 * i))).ToList();

        AssertRefused(await Controller().CreateMany(dtos), "sprints.batchSize");
    }

    [Fact]
    public async Task A_batch_across_two_projects_is_refused()
    {
        var start = new DateTime(2027, 3, 19, 0, 0, 0, DateTimeKind.Utc);

        AssertRefused(
            await Controller().CreateMany([Planned("Sprint 1", start), Planned("Sprint 2", start, projectId: 2)]),
            "sprints.batchProjects");
    }
}
