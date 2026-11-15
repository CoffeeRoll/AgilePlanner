using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.EntityFrameworkCore;

namespace AgilePlanner.Tests;

/// <summary>
/// A card operation is one transaction: the card and everything that followed from it are saved,
/// or nothing is.
/// </summary>
/// <remarks>
/// Against a real PostgreSQL, since the in-memory provider has no transactions, and through a
/// context set up as the deployed API's is (<see cref="PostgresTestDatabase.NewRetryingContext"/>).
/// With retries configured, EF Core refuses a transaction that is started the plain way, so a
/// test through a plain context would pass while every write in production failed.
///
/// The failure is made by a store of sprint scope events that cannot save. It is the first thing
/// an operation writes after the card itself, so it is where a half-saved operation would show.
/// </remarks>
public class CardTransactionPostgresTests
{
    private const long ProjectId = 1;
    private const long BoardId = 10;
    private const long ColumnId = 20;
    private const long LaneId = 30;
    private const long SprintId = 40;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static async Task<PostgresTestDatabase> SeededAsync()
    {
        Assert.SkipUnless(PostgresTestDatabase.Available, "AGP_TEST_POSTGRES is not set.");
        var database = PostgresTestDatabase.Create("agp_transactions");
        await using var db = database.NewContext();
        await db.Database.MigrateAsync(Cancel);
        CardPlacementWorld.Seed(db, ProjectId, BoardId, ColumnId, LaneId, SprintId);
        // Active, so that a card entering or leaving it is a scope change to record.
        (await db.Sprints.SingleAsync(Cancel)).IsActive = true;
        await db.SaveChangesAsync(Cancel);
        return database;
    }

    [Fact]
    public async Task A_card_whose_scope_event_cannot_be_saved_is_not_created()
    {
        await using var database = await SeededAsync();
        await using var request = database.NewRetryingContext();
        var service = CardServiceHarness.Build(request, scopeEvents: new CannotSave());

        await Assert.ThrowsAsync<StoreDown>(() => service.AddAsync(Create("Planned", SprintId), "admin"));

        await using var check = database.NewContext();
        Assert.Empty(await check.Cards.ToListAsync(Cancel));
    }

    [Fact]
    public async Task A_change_whose_scope_event_cannot_be_saved_changes_nothing()
    {
        await using var database = await SeededAsync();
        long cardId;
        await using (var setup = database.NewRetryingContext())
        {
            cardId = (await CardServiceHarness.Build(setup).AddAsync(Create("Backlog", sprintId: null), "admin")).Id;
        }

        await using (var request = database.NewRetryingContext())
        {
            var service = CardServiceHarness.Build(request, scopeEvents: new CannotSave());
            await Assert.ThrowsAsync<StoreDown>(() => service.AssignToSprintAsync(cardId, SprintId));
        }

        await using var check = database.NewContext();
        Assert.Null((await check.Cards.SingleAsync(Cancel)).SprintId);
    }

    /// <summary>
    /// Deleting a card deletes its subtasks first, each through the same method. The subtask is in
    /// the sprint and the parent is not, so the failure comes after the subtask is already gone,
    /// and the transaction is what brings it back.
    /// </summary>
    [Fact]
    public async Task A_delete_that_fails_part_way_leaves_the_card_and_its_subtasks()
    {
        await using var database = await SeededAsync();
        await using (var setup = database.NewContext())
        {
            setup.Cards.Add(Card(id: 1, "Parent"));
            await setup.SaveChangesAsync(Cancel);
            var subtask = Card(id: 2, "Subtask");
            subtask.ParentId = 1;
            subtask.SprintId = SprintId;
            setup.Cards.Add(subtask);
            await setup.SaveChangesAsync(Cancel);
        }

        await using (var request = database.NewRetryingContext())
        {
            var service = CardServiceHarness.Build(request, scopeEvents: new CannotSave());
            await Assert.ThrowsAsync<StoreDown>(() => service.DeleteAsync(1));
        }

        await using var check = database.NewContext();
        Assert.Equal([false, false], await check.Cards.OrderBy(c => c.Id).Select(c => c.IsDeleted).ToListAsync(Cancel));
    }

    /// <summary>
    /// A number taken by another request is refused by the index and read again. Inside a
    /// transaction that only works because the refused save is undone on its own, leaving the
    /// transaction usable.
    /// </summary>
    [Fact]
    public async Task Cards_created_at_once_through_the_service_get_consecutive_numbers()
    {
        await using var database = await SeededAsync();

        const int racers = 4;
        await Task.WhenAll(Enumerable.Range(0, racers).Select(async i =>
        {
            await using var request = database.NewRetryingContext();
            await CardServiceHarness.Build(request).AddAsync(Create($"Card {i}", SprintId), "admin");
        }));

        await using var check = database.NewContext();
        Assert.Equal(
            Enumerable.Range(1, racers),
            await check.Cards.OrderBy(c => c.Number).Select(c => c.Number).ToListAsync(Cancel));
        Assert.Equal(racers, await check.SprintScopeEvents.CountAsync(Cancel));
    }

    private static CreateCardDto Create(string title, long? sprintId) => new()
    {
        ProjectId = ProjectId,
        Title = title,
        Type = (int)CardType.Task,
        SprintId = sprintId,
    };

    private static Card Card(long id, string title) => new()
    {
        Id = id,
        ProjectId = ProjectId,
        Number = (int)id,
        Title = title,
        CardTypeId = (long)CardType.Task,
        State = WorkflowState.NewName,
        SortOrder = CardRank.At((int)id),
        CreatedByName = "admin",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow,
    };

    /// <summary>
    /// The failure these tests cause. A type of its own, so that a test expecting it cannot be
    /// satisfied by some other failure, such as a transaction that could not be started.
    /// </summary>
    private sealed class StoreDown() : Exception("The scope event could not be saved.");

    /// <summary>
    /// A store of sprint scope events that fails on every save.
    /// </summary>
    private sealed class CannotSave : ISprintScopeEventRepository
    {
        public Task AddAsync(SprintScopeEvent scopeEvent) => throw new StoreDown();

        public Task<IReadOnlyList<SprintScopeEvent>> GetBySprintAsync(long sprintId) =>
            Task.FromResult<IReadOnlyList<SprintScopeEvent>>([]);
    }
}
