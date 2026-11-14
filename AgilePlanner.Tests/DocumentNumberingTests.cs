using AgilePlanner.ApiService.Repositories;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// How a new requirement, test plan, test run and step set is numbered. What happens when two are
/// numbered at once needs a real database, and is in <see cref="DocumentNumberingPostgresTests"/>.
/// </summary>
public class DocumentNumberingTests : IDisposable
{
    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    [Fact]
    public Task A_requirement_follows_the_highest_number_its_project_ever_had() =>
        FollowsTheHighestAsync(
            (project, number) => new Requirement { ProjectId = project, Number = number, Title = "R", CreatedByName = "admin" },
            row => new RequirementRepository(_db).AddNumberedAsync(row));

    [Fact]
    public Task A_test_plan_follows_the_highest_number_its_project_ever_had() =>
        FollowsTheHighestAsync(
            (project, number) => new TestPlan { ProjectId = project, Number = number, Title = "P", CreatedByName = "admin" },
            row => new TestPlanRepository(_db).AddNumberedAsync(row));

    [Fact]
    public Task A_test_run_follows_the_highest_number_its_project_ever_had() =>
        FollowsTheHighestAsync(
            (project, number) => new TestRun { ProjectId = project, TestPlanId = 1, Number = number, CreatedByName = "admin" },
            row => new TestRunRepository(_db).AddNumberedAsync(row));

    [Fact]
    public Task A_step_set_follows_the_highest_number_its_project_ever_had() =>
        FollowsTheHighestAsync(
            (project, number) => new TestStepTemplate { ProjectId = project, Number = number, Name = "S", CreatedByName = "admin" },
            row => new TestStepTemplateRepository(_db).AddNumberedAsync(row));

    /// <summary>
    /// A deleted row's number is never given out again: a ref somebody kept must not start
    /// opening something else. Another project's numbers have no bearing, and a project with
    /// nothing in it starts at one.
    /// </summary>
    private async Task FollowsTheHighestAsync<T>(Func<long, int, T> row, Func<T, Task> add)
        where T : AuditableEntity, INumberedInProject
    {
        var deleted = row(1, 3);
        deleted.IsDeleted = true;
        _db.AddRange(row(1, 1), row(1, 2), deleted, row(2, 40));
        await _db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var next = row(1, 0);
        var first = row(7, 0);

        await add(next);
        await add(first);

        Assert.Equal((4, 1), (next.Number, first.Number));
    }
}
