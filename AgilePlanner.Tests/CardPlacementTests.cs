using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// What the card service does with a board, column, lane or sprint that is not there.
/// </summary>
/// <remarks>
/// The database refuses a card that names a missing row, so the service has to decide before it
/// saves. A save that only carries the placement along drops what is missing and keeps the rest.
/// A request that is itself a placement is not found. That the database then accepts what the
/// service saves is in <see cref="CardReferencePostgresTests"/>.
/// </remarks>
public class CardPlacementTests : IDisposable
{
    private const long ProjectId = 1;
    private const long BoardId = 10;
    private const long ColumnId = 20;
    private const long LaneId = 30;
    private const long SprintId = 40;
    private const long Missing = 987_654;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public CardPlacementTests()
    {
        CardPlacementWorld.Seed(_db, ProjectId, BoardId, ColumnId, LaneId, SprintId);
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task The_editor_s_save_keeps_the_edit_and_drops_a_column_that_was_removed()
    {
        var service = CardServiceHarness.Build(_db);
        var card = await service.AddAsync(Create(columnId: ColumnId, swimlaneId: LaneId, sprintId: SprintId), "admin");

        var saved = await service.UpdateAsync(card.Id, new UpdateCardDto
        {
            Title = "Renamed",
            Type = (int)CardType.Task,
            BoardId = BoardId,
            ColumnId = Missing,
            SwimlaneId = Missing,
            SprintId = SprintId,
        });

        Assert.NotNull(saved);
        Assert.Equal("Renamed", saved.Title);
        Assert.Equal((BoardId, null, null, SprintId), (saved.BoardId, saved.ColumnId, saved.SwimlaneId, saved.SprintId));
    }

    [Fact]
    public async Task A_new_card_that_names_a_sprint_and_a_board_that_are_not_there_is_created_without_them()
    {
        var service = CardServiceHarness.Build(_db);
        var create = Create(columnId: ColumnId, swimlaneId: null, sprintId: Missing);
        create.BoardId = Missing;

        var card = await service.AddAsync(create, "admin");

        // The column is there, and says which board it is on.
        Assert.Equal((BoardId, ColumnId, null), (card.BoardId, card.ColumnId, card.SprintId));
    }

    [Fact]
    public async Task A_move_to_a_column_or_a_lane_that_is_not_there_is_not_found_and_moves_nothing()
    {
        var service = CardServiceHarness.Build(_db);
        var card = await service.AddAsync(Create(columnId: ColumnId, swimlaneId: LaneId, sprintId: SprintId), "admin");

        var toMissingColumn = await service.MoveAsync(card.Id, new MoveCardDto { ColumnId = Missing, SwimlaneId = LaneId });
        var toMissingLane = await service.MoveAsync(card.Id, new MoveCardDto { ColumnId = ColumnId, SwimlaneId = Missing });

        Assert.Null(toMissingColumn);
        Assert.Null(toMissingLane);
        var after = await _db.Cards.FindAsync([card.Id], TestContext.Current.CancellationToken);
        Assert.Equal((ColumnId, LaneId), (after!.ColumnId, after.SwimlaneId));
    }

    [Fact]
    public async Task A_card_cannot_be_put_in_a_sprint_that_is_not_there_or_is_archived()
    {
        var service = CardServiceHarness.Build(_db);
        var card = await service.AddAsync(Create(columnId: null, swimlaneId: null, sprintId: null), "admin");
        _db.Sprints.Add(new Sprint { Id = 41, ProjectId = ProjectId, Name = "Archived", CreatedByName = "admin", IsDeleted = true });
        await _db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Null(await service.AssignToSprintAsync(card.Id, Missing));
        Assert.Null(await service.AssignToSprintAsync(card.Id, 41));
        Assert.Equal(SprintId, (await service.AssignToSprintAsync(card.Id, SprintId))!.SprintId);
    }

    private static CreateCardDto Create(long? columnId, long? swimlaneId, long? sprintId) => new()
    {
        ProjectId = ProjectId,
        Title = "A card",
        Type = (int)CardType.Task,
        ColumnId = columnId,
        SwimlaneId = swimlaneId,
        SprintId = sprintId,
    };
}
