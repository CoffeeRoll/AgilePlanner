using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// The two rules a board's columns are held to: a column always names a workflow state, and a
/// board always has enough columns to express a flow.
/// </summary>
/// <remarks>
/// Both are small and both are load-bearing. A column's mapped state is how cards find their
/// column, so a column that ends up with none is a column no card can ever be drawn in. And the
/// minimum exists because deleting is one-way: the cards in a removed column do not move, they
/// become orphans, and a board reduced to a single column has nowhere to drag anything.
/// </remarks>
public class BoardColumnRulesTests : IDisposable
{
    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    private ColumnService NewService() => new(new ColumnRepository(_db), TestMapper.Instance);

    private long AddBoard()
    {
        var board = new Board { ProjectId = 1, Name = "Board", CreatedByName = "tester" };
        _db.Set<Board>().Add(board);
        _db.SaveChanges();
        return board.Id;
    }

    private async Task<BoardColumnDto> AddColumn(long boardId, string name, string? mapped = null) =>
        await NewService().AddAsync(new CreateBoardColumnDto
        {
            BoardId = boardId,
            Name = name,
            MappedState = mapped,
        });

    // ---- a column names a state -----------------------------------------------------------

    /// <summary>
    /// The common case: a column called "In Progress" shows the "In Progress" state, and saying so
    /// twice would be noise in the editor.
    /// </summary>
    [Fact]
    public async Task A_column_with_no_explicit_state_represents_the_one_named_after_it()
    {
        var column = await AddColumn(AddBoard(), "In Progress");

        Assert.Equal("In Progress", column.MappedState);
    }

    [Fact]
    public async Task An_explicit_state_is_kept_and_trimmed()
    {
        var column = await AddColumn(AddBoard(), "Doing", "  In Progress  ");

        Assert.Equal("In Progress", column.MappedState);
    }

    /// <summary>
    /// Whitespace is not a state. Falling back to the column's name leaves it usable rather than
    /// invisible to every card.
    /// </summary>
    [Fact]
    public async Task A_blank_state_falls_back_to_the_column_name()
    {
        var column = await AddColumn(AddBoard(), "Doing", "   ");

        Assert.Equal("Doing", column.MappedState);
    }

    /// <summary>
    /// The same fallback must not apply on update, where blank means "the caller did not send
    /// one". Treating it as a rename would silently repoint the column at a different state and
    /// empty it.
    /// </summary>
    [Fact]
    public async Task Renaming_a_column_does_not_repoint_it_at_a_new_state()
    {
        var boardId = AddBoard();
        var column = await AddColumn(boardId, "Doing", "In Progress");
        var svc = NewService();

        var updated = await svc.UpdateAsync(column.Id, new UpdateBoardColumnDto
        {
            Name = "Work In Flight",
            Position = column.Position,
            MappedState = null,
        });

        Assert.Equal("Work In Flight", updated!.Name);
        Assert.Equal("In Progress", updated.MappedState);
    }

    [Fact]
    public async Task A_columns_state_can_be_changed_explicitly()
    {
        var column = await AddColumn(AddBoard(), "Doing", "In Progress");

        var updated = await NewService().UpdateAsync(column.Id, new UpdateBoardColumnDto
        {
            Name = "Doing",
            Position = column.Position,
            MappedState = "In Review",
        });

        Assert.Equal("In Review", updated!.MappedState);
    }

    [Fact]
    public async Task Updating_a_column_that_does_not_exist_reports_nothing()
        => Assert.Null(await NewService().UpdateAsync(9999, new UpdateBoardColumnDto { Name = "x" }));

    // ---- a board keeps enough columns ------------------------------------------------------

    [Fact]
    public async Task A_column_can_be_deleted_while_three_remain()
    {
        var boardId = AddBoard();
        var doomed = await AddColumn(boardId, "To Do");
        await AddColumn(boardId, "Doing");
        await AddColumn(boardId, "Done");

        Assert.True(await NewService().DeleteAsync(doomed.Id));
        Assert.Equal(2, (await NewService().GetByBoardAsync(boardId)).Count);
    }

    /// <summary>
    /// Refused rather than ignored: the message reaches the user as a 400, because a delete that
    /// silently did nothing would look like a bug in the board.
    /// </summary>
    [Fact]
    public async Task Deleting_down_to_one_column_is_refused()
    {
        var boardId = AddBoard();
        var doomed = await AddColumn(boardId, "To Do");
        await AddColumn(boardId, "Done");

        var refused = await Assert.ThrowsAsync<ApiErrorException>(
            () => NewService().DeleteAsync(doomed.Id));

        Assert.Equal("boards.tooFewColumns", refused.Error.Code);
        Assert.Equal(2, (await NewService().GetByBoardAsync(boardId)).Count);
    }

    /// <summary>
    /// The count is per board, so a second board's columns must not license emptying this one.
    /// </summary>
    [Fact]
    public async Task Another_boards_columns_do_not_count_towards_the_minimum()
    {
        var boardId = AddBoard();
        var doomed = await AddColumn(boardId, "To Do");
        await AddColumn(boardId, "Done");

        var other = AddBoard();
        await AddColumn(other, "A");
        await AddColumn(other, "B");
        await AddColumn(other, "C");

        await Assert.ThrowsAsync<ApiErrorException>(() => NewService().DeleteAsync(doomed.Id));
    }

    [Fact]
    public async Task Deleting_a_column_that_does_not_exist_reports_failure()
        => Assert.False(await NewService().DeleteAsync(9999));
}
