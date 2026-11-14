using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.EntityFrameworkCore;

namespace AgilePlanner.Tests;

/// <summary>
/// Dragging a card puts it where it was dropped and writes that card, and no other.
/// </summary>
/// <remarks>
/// A drag used to renumber every card in the cell, or in the whole project, and stamp each as
/// updated. A search for what changed today then found cards nobody had touched. Each test here
/// seeds cards with known ranks, drags one, and checks both the order and that the others still
/// hold the rank and the timestamp they were seeded with.
/// </remarks>
public class CardOrderTests : IDisposable
{
    private const long ProjectId = 1;
    private const long BoardId = 10;
    private const long Doing = 20;
    private const long Done = 21;
    private const long LaneId = 30;
    private const long SprintId = 40;

    private static readonly DateTime Seeded = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public CardOrderTests()
    {
        CardPlacementWorld.Seed(_db, ProjectId, BoardId, Doing, LaneId, SprintId);
        _db.Columns.Add(new BoardColumn { Id = Done, BoardId = BoardId, Name = "Done", Position = 1 });
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Dropped_between_two_cards_of_a_cell_it_lands_there_and_only_it_is_written()
    {
        await SeedAsync(("A", 1, Doing), ("B", 2, Doing), ("C", 3, Doing), ("D", 4, Doing));

        await MoveAsync("D", Doing, index: 1);

        Assert.Equal(["A", "D", "B", "C"], await CellAsync(Doing));
        await AssertOnlyWrittenAsync("D");
    }

    /// <summary>
    /// X is not on the board, and sits before A in the project's order. D is dropped above A, and
    /// nobody dragged it above X.
    /// </summary>
    [Fact]
    public async Task Dropped_first_in_a_cell_it_goes_directly_before_the_first_card_there()
    {
        await SeedAsync(("X", 1, null), ("A", 2, Doing), ("B", 3, Doing), ("D", 4, Doing));

        await MoveAsync("D", Doing, index: 0);

        Assert.Equal(["X", "D", "A", "B"], await ProjectAsync());
        await AssertOnlyWrittenAsync("D");
    }

    [Fact]
    public async Task Dropped_last_in_a_cell_it_goes_directly_after_the_last_card_there()
    {
        await SeedAsync(("A", 1, Doing), ("B", 2, Doing), ("X", 3, null), ("D", 4, Done));

        await MoveAsync("D", Doing, index: 2);

        Assert.Equal(["A", "B", "D", "X"], await ProjectAsync());
        Assert.Equal(["A", "B", "D"], await CellAsync(Doing));
        await AssertOnlyWrittenAsync("D");
    }

    [Fact]
    public async Task Dropped_into_an_empty_cell_or_with_no_place_named_it_keeps_its_rank()
    {
        await SeedAsync(("A", 1, Doing), ("B", 2, Doing), ("D", 4, Doing));

        await MoveAsync("A", Done, index: 0);
        await MoveAsync("D", Done, index: null);

        Assert.Equal(CardRank.At(0), (await CardAsync("A")).SortOrder);
        Assert.Equal(CardRank.At(3), (await CardAsync("D")).SortOrder);
        Assert.Equal(["A", "D"], await CellAsync(Done));
    }

    [Fact]
    public async Task A_list_drag_puts_a_card_directly_before_or_after_another()
    {
        await SeedAsync(("A", 1, null), ("B", 2, null), ("C", 3, null), ("D", 4, null));
        var service = CardServiceHarness.Build(_db);

        await service.ReorderAsync(await IdAsync("D"), new ReorderCardDto { BeforeCardId = await IdAsync("B") });
        Assert.Equal(["A", "D", "B", "C"], await ProjectAsync());
        await AssertOnlyWrittenAsync("D");

        await service.ReorderAsync(await IdAsync("A"), new ReorderCardDto { AfterCardId = await IdAsync("C") });
        Assert.Equal(["D", "B", "C", "A"], await ProjectAsync());
        await AssertOnlyWrittenAsync("D", "A");
    }

    [Fact]
    public async Task Dragged_beside_nothing_or_beside_a_card_of_another_project_it_goes_last()
    {
        await SeedAsync(("A", 1, null), ("B", 2, null), ("C", 3, null));
        _db.Projects.Add(new Project { Id = 2, Name = "Other", Key = "OTH", CreatedByName = "admin" });
        var elsewhere = NewCard("Elsewhere", 1, null);
        elsewhere.ProjectId = 2;
        _db.Cards.Add(elsewhere);
        await _db.SaveChangesAsync(Cancel);
        var service = CardServiceHarness.Build(_db);

        await service.ReorderAsync(await IdAsync("A"), new ReorderCardDto { BeforeCardId = elsewhere.Id });
        Assert.Equal(["B", "C", "A"], await ProjectAsync());

        await service.ReorderAsync(await IdAsync("B"), new ReorderCardDto());
        Assert.Equal(["C", "A", "B"], await ProjectAsync());
    }

    /// <summary>
    /// Ranks one apart are what every card had before ranks were spaced, and what sixteen drops
    /// into one spot come to. The drop still lands, and the project comes out with room again.
    /// </summary>
    [Fact]
    public async Task With_no_room_between_two_cards_the_project_is_ranked_afresh_in_order()
    {
        _db.Cards.AddRange(Ranked("A", 5), Ranked("B", 6), Ranked("C", 6), Ranked("D", 7));
        await _db.SaveChangesAsync(Cancel);
        var service = CardServiceHarness.Build(_db);

        // Between A and B, which are one apart.
        await service.ReorderAsync(await IdAsync("D"), new ReorderCardDto { BeforeCardId = await IdAsync("B") });
        Assert.Equal(["A", "D", "B", "C"], await ProjectAsync());
        Assert.Equal(
            [CardRank.At(0), CardRank.At(1), CardRank.At(2), CardRank.At(3)],
            await _db.Cards.OrderBy(c => c.SortOrder).Select(c => c.SortOrder!.Value).ToListAsync(Cancel));
    }

    [Fact]
    public async Task A_new_card_goes_last_in_its_own_project_whatever_another_project_holds()
    {
        await SeedAsync(("A", 1, null), ("B", 2, null));
        _db.Projects.Add(new Project { Id = 2, Name = "Other", Key = "OTH", CreatedByName = "admin" });
        var elsewhere = NewCard("Elsewhere", 900, null);
        elsewhere.ProjectId = 2;
        _db.Cards.Add(elsewhere);
        await _db.SaveChangesAsync(Cancel);

        var created = await CardServiceHarness.Build(_db).AddAsync(
            new CreateCardDto { ProjectId = ProjectId, Title = "New", Type = (int)CardType.Task }, "admin");

        Assert.Equal(CardRank.At(2), created.SortOrder);
        Assert.Equal(["A", "B", "New"], await ProjectAsync());
    }

    // ---- The cards ----

    /// <summary>
    /// Cards by title, each at a place in the project's order (counted from one) and in a column
    /// or none.
    /// </summary>
    private async Task SeedAsync(params (string Title, int Place, long? Column)[] cards)
    {
        _db.Cards.AddRange(cards.Select(c => NewCard(c.Title, c.Place, c.Column)));
        await _db.SaveChangesAsync(Cancel);
    }

    private static Card NewCard(string title, int place, long? column) => new()
    {
        ProjectId = ProjectId,
        Number = place,
        Title = title,
        CardTypeId = (long)CardType.Task,
        State = "New",
        CreatedByName = "admin",
        BoardId = column is null ? null : BoardId,
        ColumnId = column,
        SortOrder = CardRank.At(place - 1),
        CreatedAt = Seeded,
        UpdatedAt = Seeded,
    };

    private static Card Ranked(string title, long rank)
    {
        var card = NewCard(title, (int)rank, null);
        card.Number = title[0];
        card.SortOrder = rank;
        return card;
    }

    private async Task MoveAsync(string title, long column, int? index)
    {
        var moved = await CardServiceHarness.Build(_db).MoveAsync(
            await IdAsync(title), new MoveCardDto { ColumnId = column, TargetIndex = index });
        Assert.NotNull(moved);
    }

    private Task<Card> CardAsync(string title) =>
        _db.Cards.AsNoTracking().SingleAsync(c => c.ProjectId == ProjectId && c.Title == title, Cancel);

    private async Task<long> IdAsync(string title) => (await CardAsync(title)).Id;

    private Task<List<string>> ProjectAsync() => _db.Cards.AsNoTracking()
        .Where(c => c.ProjectId == ProjectId)
        .OrderBy(c => c.SortOrder).ThenBy(c => c.Id)
        .Select(c => c.Title)
        .ToListAsync(Cancel);

    private Task<List<string>> CellAsync(long column) => _db.Cards.AsNoTracking()
        .Where(c => c.ColumnId == column)
        .OrderBy(c => c.SortOrder).ThenBy(c => c.Id)
        .Select(c => c.Title)
        .ToListAsync(Cancel);

    /// <summary>
    /// Every card but the ones dragged still has the rank and the timestamp it was seeded with.
    /// </summary>
    private async Task AssertOnlyWrittenAsync(params string[] dragged)
    {
        var cards = await _db.Cards.AsNoTracking().Where(c => c.ProjectId == ProjectId).ToListAsync(Cancel);
        foreach (var card in cards.Where(c => !dragged.Contains(c.Title)))
        {
            Assert.Equal((card.Title, CardRank.At(card.Number - 1), Seeded), (card.Title, card.SortOrder!.Value, card.UpdatedAt));
        }
        Assert.All(cards.Where(c => dragged.Contains(c.Title)), c => Assert.NotEqual(Seeded, c.UpdatedAt));
    }
}
