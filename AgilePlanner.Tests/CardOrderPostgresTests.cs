using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AgilePlanner.Tests;

/// <summary>
/// The upgrade to spaced ranks keeps the order every list shows, and the queries that place a
/// dropped card run on PostgreSQL as they do in memory.
/// </summary>
public class CardOrderPostgresTests
{
    /// <summary>
    /// The migration before the one that spaces the ranks.
    /// </summary>
    private const string BeforeSpacedRanks = "20261114200005_CardForeignKeys";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static PostgresTestDatabase Database()
    {
        Assert.SkipUnless(PostgresTestDatabase.Available, "AGP_TEST_POSTGRES is not set.");
        return PostgresTestDatabase.Create("agp_order");
    }

    /// <summary>
    /// Before the upgrade each board cell counted its cards from zero, so cards in different
    /// cells shared a number, and a card never dragged had none. Lists broke a tie by id and
    /// showed a card with no number last. The upgrade keeps exactly that order.
    /// </summary>
    [Fact]
    public async Task Upgrading_gives_every_card_its_own_rank_in_the_order_it_was_shown()
    {
        await using var database = Database();
        await using var db = database.NewContext();
        var migrator = db.GetInfrastructure().GetRequiredService<IMigrator>();
        await migrator.MigrateAsync(BeforeSpacedRanks, Cancel);
        db.Projects.AddRange(Project(1), Project(2));
        db.Cards.AddRange(
            Card(id: 1, projectId: 1, order: 0),
            Card(id: 2, projectId: 1, order: 1),
            Card(id: 3, projectId: 1, order: 0),
            Card(id: 4, projectId: 1, order: null),
            Card(id: 5, projectId: 1, order: 1, deleted: true),
            Card(id: 6, projectId: 2, order: 7));
        await PostgresTestDatabase.SaveIntoOlderTablesAsync(db, Cancel);

        await migrator.MigrateAsync(cancellationToken: Cancel);

        await using var after = database.NewContext();
        var ranks = await after.Cards.OrderBy(c => c.Id).Select(c => c.SortOrder).ToListAsync(Cancel);
        // Project 1 was shown as 1, 3, 2, 5, 4. Project 2 has one card, which is its first.
        long?[] expected =
        [
            CardRank.At(0), CardRank.At(2), CardRank.At(1), CardRank.At(4), CardRank.At(3), CardRank.At(0),
        ];
        Assert.Equal(expected, ranks);
    }

    [Fact]
    public async Task A_drop_on_the_board_and_a_drag_in_a_list_each_land_where_they_were_dropped()
    {
        await using var database = Database();
        await using (var setup = database.NewContext())
        {
            await setup.Database.MigrateAsync(Cancel);
            CardPlacementWorld.Seed(setup, projectId: 1, boardId: 10, columnId: 20, laneId: 30, sprintId: 40);
            setup.Cards.AddRange(
                Card(id: 1, projectId: 1, order: CardRank.At(0), columnId: 20),
                Card(id: 2, projectId: 1, order: CardRank.At(1), columnId: 20),
                Card(id: 3, projectId: 1, order: CardRank.At(2)),
                Card(id: 4, projectId: 1, order: CardRank.At(3)));
            await setup.SaveChangesAsync(Cancel);
        }

        await using (var request = database.NewContext())
        {
            // Card 4 to the top of the column, above card 1.
            Assert.NotNull(await CardServiceHarness.Build(request).MoveAsync(
                4, new MoveCardDto { ColumnId = 20, TargetIndex = 0 }));
        }
        await using (var request = database.NewContext())
        {
            // Card 1 directly after card 3, in the project's list.
            Assert.NotNull(await CardServiceHarness.Build(request).ReorderAsync(1, new ReorderCardDto { AfterCardId = 3 }));
        }

        await using var check = database.NewContext();
        var order = await check.Cards.OrderBy(c => c.SortOrder).ThenBy(c => c.Id).Select(c => c.Id).ToListAsync(Cancel);
        Assert.Equal([4L, 2L, 3L, 1L], order);
    }

    private static Project Project(long id) =>
        new() { Id = id, Name = $"P{id}", Key = $"P{id}", CreatedByName = "admin" };

    private static Card Card(long id, long projectId, long? order, long? columnId = null, bool deleted = false) => new()
    {
        Id = id,
        ProjectId = projectId,
        Number = (int)id,
        Title = $"Card {id}",
        CardTypeId = (long)CardType.Task,
        State = "New",
        CreatedByName = "admin",
        BoardId = columnId is null ? null : 10,
        ColumnId = columnId,
        SortOrder = order,
        IsDeleted = deleted,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow,
    };
}
