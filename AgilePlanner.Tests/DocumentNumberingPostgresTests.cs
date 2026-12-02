using AgilePlanner.ApiService.Repositories;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AgilePlanner.Tests;

/// <summary>
/// A requirement, a test plan, a test run and a step set are each numbered once in their project,
/// as a card is, and stay so when two are created at once.
/// </summary>
/// <remarks>
/// Against a real PostgreSQL, for the reason <see cref="CardNumberingPostgresTests"/> gives. Each
/// kind is numbered through its own repository, which says which project to hold and how to read
/// its highest number, so each is tried: a mistake in either shows only when two people press
/// Save together.
/// </remarks>
public class DocumentNumberingPostgresTests
{
    /// <summary>
    /// The migration before the one that makes these numbers unique.
    /// </summary>
    private const string BeforeUniqueNumbers = "20261114141349_UniqueCardNumbers";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static PostgresTestDatabase Database()
    {
        Assert.SkipUnless(PostgresTestDatabase.Available, "AGP_TEST_POSTGRES is not set.");
        return PostgresTestDatabase.Create("agp_documents");
    }

    [Fact]
    public Task A_requirement_created_while_another_is_being_saved_takes_the_next_number() =>
        WaitsItsTurnAsync(Requirement, (db, row) => new RequirementRepository(db).AddNumberedAsync(row));

    [Fact]
    public Task A_test_plan_created_while_another_is_being_saved_takes_the_next_number() =>
        WaitsItsTurnAsync(Plan, (db, row) => new TestPlanRepository(db).AddNumberedAsync(row));

    [Fact]
    public Task A_test_run_created_while_another_is_being_saved_takes_the_next_number() =>
        WaitsItsTurnAsync(Run, (db, row) => new TestRunRepository(db).AddNumberedAsync(row));

    [Fact]
    public Task A_step_set_created_while_another_is_being_saved_takes_the_next_number() =>
        WaitsItsTurnAsync(StepSet, (db, row) => new TestStepTemplateRepository(db).AddNumberedAsync(row));

    /// <summary>
    /// The first row is saved in a transaction left open, so the second request has to wait for
    /// it. Once it commits, the second takes the number after it.
    /// </summary>
    private static async Task WaitsItsTurnAsync<T>(Func<long, int, T> row, Func<ApplicationDbContext, T, Task> add)
        where T : class, INumberedInProject
    {
        await using var database = Database();
        await using (var setup = database.NewContext())
        {
            await setup.Database.MigrateAsync(Cancel);
            await SeedAsync(setup, row(1, 1));
        }
        await using var first = database.NewContext();
        await using var transaction = await first.Database.BeginTransactionAsync(Cancel);
        var firstRow = row(1, 0);
        await add(first, firstRow);

        await using var request = database.NewRetryingContext();
        var secondRow = row(1, 0);
        var second = Task.Run(() => add(request, secondRow), Cancel);

        Assert.True(await database.WaitUntilBlockedAsync(second, Cancel), "The second request did not wait for the first.");
        await transaction.CommitAsync(Cancel);
        await second;

        Assert.Equal((2, 3), (firstRow.Number, secondRow.Number));
    }

    [Fact]
    public async Task Requirements_created_at_the_same_moment_get_consecutive_numbers()
    {
        await using var database = Database();
        await using (var setup = database.NewContext())
        {
            await setup.Database.MigrateAsync(Cancel);
            await SeedAsync<Requirement>(setup);
        }

        const int racers = 25;
        await Task.WhenAll(Enumerable.Range(0, racers).Select(_ => Task.Run(async () =>
        {
            await using var db = database.NewRetryingContext();
            await new RequirementRepository(db).AddNumberedAsync(Requirement(1, 0));
        }, Cancel)));

        await using var check = database.NewContext();
        var numbers = await check.Set<Requirement>().OrderBy(r => r.Number).Select(r => r.Number).ToListAsync(Cancel);
        Assert.Equal(Enumerable.Range(1, racers), numbers);
    }

    /// <summary>
    /// Nothing stopped two of these sharing a number before. The upgrade separates any that do,
    /// or the index cannot be built and the upgrade stops there.
    /// </summary>
    [Fact]
    public async Task Upgrading_separates_plans_runs_and_step_sets_that_share_a_number()
    {
        await using var database = Database();
        await using var db = database.NewContext();
        var migrator = db.GetInfrastructure().GetRequiredService<IMigrator>();
        await migrator.MigrateAsync(BeforeUniqueNumbers, Cancel);
        db.Projects.AddRange(Project(1), Project(2));
        // Plan 1 exists already for the runs to belong to, and is itself one of the duplicates.
        db.AddRange(Shared(Plan));
        await PostgresTestDatabase.SaveIntoOlderTablesAsync(db, Cancel);
        db.AddRange(Shared(Run));
        db.AddRange(Shared(StepSet));
        await PostgresTestDatabase.SaveIntoOlderTablesAsync(db, Cancel);

        await migrator.MigrateAsync(cancellationToken: Cancel);

        await using var after = database.NewContext();
        // In each project the first row with a number keeps it. The later ones follow the
        // project's highest, in the order they were created.
        int[] separated = [1, 2, 4, 3, 1, 2];
        Assert.Equal(separated, await NumbersByIdAsync<TestPlan>(after));
        Assert.Equal(separated, await NumbersByIdAsync<TestRun>(after));
        Assert.Equal(separated, await NumbersByIdAsync<TestStepTemplate>(after));
    }

    /// <summary>
    /// Project 1 holds 1, 2, 2, 3 and project 2 holds 1, 1, in the order created.
    /// </summary>
    private static T[] Shared<T>(Func<long, int, T> row) where T : AuditableEntity
    {
        T[] rows = [row(1, 1), row(1, 2), row(1, 2), row(1, 3), row(2, 1), row(2, 1)];
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i].Id = i + 1;
        }
        return rows;
    }

    private static Task<List<int>> NumbersByIdAsync<T>(ApplicationDbContext db)
        where T : AuditableEntity, INumberedInProject =>
        db.Set<T>().OrderBy(r => r.Id).Select(r => r.Number).ToListAsync(Cancel);

    /// <summary>
    /// A project, a test plan for runs to belong to, and whatever the test already has in it.
    /// </summary>
    private static async Task SeedAsync<T>(ApplicationDbContext db, params T[] existing) where T : class
    {
        db.Projects.Add(Project(1));
        if (typeof(T) == typeof(TestRun))
        {
            // Saved first, with the id the runs name: nothing else tells the two saves apart.
            var plan = Plan(1, 1);
            plan.Id = 1;
            db.Add(plan);
            await db.SaveChangesAsync(Cancel);
        }
        db.AddRange(existing);
        await db.SaveChangesAsync(Cancel);
    }

    private static Project Project(long id) =>
        new() { Id = id, Name = $"P{id}", Key = $"P{id}", CreatedByName = "admin" };

    private static Requirement Requirement(long projectId, int number) =>
        new() { ProjectId = projectId, Number = number, Title = "A requirement", CreatedByName = "admin" };

    private static TestPlan Plan(long projectId, int number) =>
        new() { ProjectId = projectId, Number = number, Title = "A plan", CreatedByName = "admin" };

    /// <summary>
    /// A run of whichever plan was seeded first.
    /// </summary>
    private static TestRun Run(long projectId, int number) =>
        new() { ProjectId = projectId, TestPlanId = 1, Number = number, CreatedByName = "admin" };

    private static TestStepTemplate StepSet(long projectId, int number) =>
        new() { ProjectId = projectId, Number = number, Name = "A set", CreatedByName = "admin" };
}
