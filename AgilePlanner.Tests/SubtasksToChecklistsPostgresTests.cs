using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AgilePlanner.Tests;

/// <summary>
/// The upgrade that turns subtasks into checklist lines keeps what a subtask was used for, its
/// title and whether it was done, in the order it was shown, and archives the card rather than
/// removing it.
/// </summary>
public class SubtasksToChecklistsPostgresTests
{
    /// <summary>
    /// The migration before the one that turns subtasks into checklist lines.
    /// </summary>
    private const string BeforeSubtasksMove = "20261125205917_ChecklistCloseRule";

    private static readonly DateTime ClosedAt = new(2026, 11, 2, 15, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_live_subtask_becomes_a_line_of_its_parent_and_its_card_is_archived()
    {
        Assert.SkipUnless(PostgresTestDatabase.Available, "AGP_TEST_POSTGRES is not set.");
        await using var database = PostgresTestDatabase.Create("agp_subtasks");
        await using var db = database.NewContext();
        var migrator = db.GetInfrastructure().GetRequiredService<IMigrator>();
        await migrator.MigrateAsync(BeforeSubtasksMove, Cancel);

        db.Projects.Add(new Project { Id = 1, Name = "P1", Key = "P1", CreatedByName = "admin" });
        db.Cards.AddRange(
            Card(1, CardType.Task),
            Card(2, CardType.Subtask, parentId: 1, order: 20, state: "Closed", completedAt: ClosedAt),
            Card(3, CardType.Subtask, parentId: 1, order: 10),
            Card(4, CardType.Subtask, parentId: 1, order: 5, deleted: true),
            Card(5, CardType.Subtask, parentId: null, order: 1),
            Card(6, CardType.Task));
        await PostgresTestDatabase.SaveIntoOlderTablesAsync(db, Cancel);

        await migrator.MigrateAsync(cancellationToken: Cancel);

        await using var after = database.NewContext();
        var lines = await after.CardChecklistItems.OrderBy(i => i.Position).ToListAsync(Cancel);
        // Shown by rank: card 3, then card 2. Card 4 was already archived and card 5 had no parent.
        Assert.Equal([(1L, "Card 3", false, 0), (1L, "Card 2", true, 1)],
            lines.Select(i => (i.CardId, i.Title, i.IsDone, i.Position)));
        Assert.Null(lines[0].CompletedAt);
        Assert.Equal(ClosedAt, lines[1].CompletedAt);

        var cards = await after.Cards.OrderBy(c => c.Id).ToDictionaryAsync(c => c.Id, Cancel);
        Assert.All(new long[] { 2, 3, 4, 5 }, id => Assert.True(cards[id].IsDeleted));
        Assert.False(cards[1].IsDeleted);
        Assert.False(cards[6].IsDeleted);
        // The archive still says where each one came from.
        Assert.Equal(1, cards[2].ParentId);
        Assert.Equal("Closed", cards[2].State);
    }

    private static Card Card(
        long id, CardType type, long? parentId = null, long? order = null, string state = "New",
        DateTime? completedAt = null, bool deleted = false) => new()
    {
        Id = id,
        ProjectId = 1,
        Number = (int)id,
        Title = $"Card {id}",
        CardTypeId = (long)type,
        ParentId = parentId,
        SortOrder = order,
        State = state,
        CompletedAt = completedAt,
        IsDeleted = deleted,
        CreatedByName = "admin",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow,
    };
}
