using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// The two operations that write many cards at once, an import and a sprint's completion, each
/// run as one transaction on a connection set up as the deployed one is.
/// </summary>
/// <remarks>
/// Both save many times over. That they obey the same card rules as a single write is tested in
/// memory, beside each service's other tests; what needs a real database is the transaction
/// around them.
/// </remarks>
public class BulkCardWritesPostgresTests
{
    private const long ProjectId = 1;
    private const long SprintId = 40;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<PostgresTestDatabase> SeededAsync()
    {
        Assert.SkipUnless(PostgresTestDatabase.Available, "AGP_TEST_POSTGRES is not set.");
        var database = PostgresTestDatabase.Create("agp_bulk");
        await using var db = database.NewContext();
        await db.Database.MigrateAsync(Cancel);
        CardPlacementWorld.Seed(db, ProjectId, boardId: 10, columnId: 20, laneId: 30, SprintId);
        (await db.Sprints.SingleAsync(Cancel)).IsActive = true;
        await db.SaveChangesAsync(Cancel);
        return database;
    }

    private static TaskExportDocument File(params TaskExportItemDto[] items) => new()
    {
        Schema = 1,
        ExportedAt = DateTime.UtcNow,
        Mode = "full",
        Items = [.. items],
    };

    [Fact]
    public async Task A_file_is_imported_with_its_references_and_its_change_of_scope()
    {
        await using var database = await SeededAsync();
        var document = File(
            new TaskExportItemDto { Ref = "OLD-1", Title = "An epic", Type = "Epic" },
            new TaskExportItemDto { Ref = "OLD-2", Title = "Inside it", Type = "Task", Epic = "OLD-1", Sprint = "Sprint 1" });

        await using (var request = database.NewRetryingContext())
        {
            var result = await TaskTransferFixture.ImportOn(request)
                .ImportAsync(ProjectId, document, new ImportDecisionsDto(), "importer");
            Assert.Equal(2, result.Created);
        }

        await using var check = database.NewContext();
        var epic = await check.Cards.SingleAsync(c => c.Title == "An epic", Cancel);
        var inside = await check.Cards.SingleAsync(c => c.Title == "Inside it", Cancel);
        Assert.Equal((epic.Id, SprintId), (inside.EpicId, inside.SprintId));
        // Arriving in an active sprint is a change to its scope, as it is for a card made by hand.
        Assert.True((await check.SprintScopeEvents.SingleAsync(Cancel)).Added);
    }

    /// <summary>
    /// The scope event is the last thing an import writes, after the cards, their references and
    /// everything attached to them. A failure there used to leave all of that in the project.
    /// </summary>
    [Fact]
    public async Task A_file_that_fails_at_its_last_step_leaves_nothing_in_the_project()
    {
        await using var database = await SeededAsync();
        var document = File(
            new TaskExportItemDto { Ref = "OLD-1", Title = "An epic", Type = "Epic" },
            new TaskExportItemDto { Ref = "OLD-2", Title = "Inside it", Type = "Task", Epic = "OLD-1", Sprint = "Sprint 1" });

        await using (var request = database.NewRetryingContext())
        {
            var import = TaskTransferFixture.ImportOn(request, scopeEvents: new UnsavableScopeEvents());
            await Assert.ThrowsAsync<UnsavableScopeEvents.StoreDown>(
                () => import.ImportAsync(ProjectId, document, new ImportDecisionsDto(), "importer"));
        }

        await using var check = database.NewContext();
        Assert.Empty(await check.Cards.ToListAsync(Cancel));
    }

    [Fact]
    public async Task Completing_a_sprint_hands_back_what_is_unfinished_and_keeps_what_is_done()
    {
        await using var database = await SeededAsync();
        await using (var setup = database.NewContext())
        {
            setup.Cards.AddRange(Card(1, "Unfinished"), Card(2, "Done", done: true));
            await setup.SaveChangesAsync(Cancel);
        }

        await using (var request = database.NewRetryingContext())
        {
            Assert.NotNull(await SprintService(request).CompleteAsync(SprintId));
        }

        await using var check = database.NewContext();
        var sprints = await check.Cards.OrderBy(c => c.Id).Select(c => c.SprintId).ToListAsync(Cancel);
        Assert.Equal([null, SprintId], sprints);
        Assert.Equal(SprintStatus.Completed, (await check.Sprints.SingleAsync(Cancel)).Status);
        // Handing work back at the end is not a change of scope.
        Assert.Empty(await check.SprintScopeEvents.ToListAsync(Cancel));
    }

    private static SprintService SprintService(ApplicationDbContext db) => new(
        new SprintRepository(db),
        new CardRepository(db),
        new SprintScopeEventRepository(db),
        CardServiceHarness.Changes(db),
        new PlannerTransaction(db),
        new EntityLifecycle([], new PluginGate(db), TestNotices.Buffer(), NullLogger<EntityLifecycle>.Instance),
        TestNotices.Buffer(),
        new ChangeOrigin(db),
        TestMapper.Instance,
        NullLogger<SprintService>.Instance);

    private static Card Card(long id, string title, bool done = false) => new()
    {
        Id = id,
        ProjectId = ProjectId,
        Number = (int)id,
        Title = title,
        CardTypeId = (long)CardType.Task,
        State = done ? WorkflowState.ClosedName : WorkflowState.NewName,
        CompletedAt = done ? DateTime.UtcNow : null,
        SprintId = SprintId,
        SortOrder = CardRank.At((int)id),
        CreatedByName = "admin",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow,
    };
}
