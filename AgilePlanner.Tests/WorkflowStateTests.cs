using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// Per-project, per-card-type workflows: how one comes into existence, and what may be added to
/// or removed from it.
/// </summary>
/// <remarks>
/// A workflow is created lazily, on the first read, by copying the project's existing board
/// columns. That is the interesting part and the part nothing covered: it runs once, invisibly,
/// against whatever the project happens to look like at that moment, and if it produces the wrong
/// set the team does not see a failure. They see a workflow that quietly disagrees with their
/// board, and every card that lands in a state the board cannot show becomes an orphan.
/// </remarks>
public class WorkflowStateTests : IDisposable
{
    private const long ProjectId = 1;
    private const int TaskType = (int)CardType.Task;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    private WorkflowService NewService() => new(
        new WorkflowStateRepository(_db),
        new BoardRepository(_db),
        new ColumnRepository(_db),
        TestMapper.Instance,
        NullLogger<WorkflowService>.Instance);

    /// <summary>
    /// A board whose columns are named in order. <paramref name="mapped"/> gives a column an
    /// explicit mapped state, which is what the seeder should prefer over the column's own name.
    /// </summary>
    private long AddBoard(params (string Name, string? Mapped)[] columns)
    {
        var board = new Board { ProjectId = ProjectId, Name = "Board", CreatedByName = "tester" };
        _db.Set<Board>().Add(board);
        _db.SaveChanges();

        var position = 0;
        foreach (var (name, mapped) in columns)
        {
            _db.Set<BoardColumn>().Add(new BoardColumn
            {
                BoardId = board.Id,
                Name = name,
                MappedState = mapped,
                Position = position++,
            });
        }
        _db.SaveChanges();
        return board.Id;
    }

    private static IReadOnlyList<string> Names(IEnumerable<WorkflowStateDto> states) =>
        [.. states.Select(s => s.Name)];

    // ---- seeding -----------------------------------------------------------------------------

    /// <summary>
    /// With no board to copy, a workflow is still a workflow: the two fixed states exist so cards
    /// have somewhere to start and somewhere to finish.
    /// </summary>
    [Fact]
    public async Task A_project_with_no_board_still_gets_the_two_fixed_states()
    {
        var states = await NewService().ListAsync(ProjectId, TaskType);

        Assert.Equal([WorkflowState.NewName, WorkflowState.ClosedName], Names(states));
        Assert.All(states, s => Assert.True(s.IsFixed));
    }

    [Fact]
    public async Task The_first_read_seeds_the_intermediates_from_the_board_columns()
    {
        AddBoard(("Backlog", null), ("In Progress", null), ("Done", null));

        var states = await NewService().ListAsync(ProjectId, TaskType);

        Assert.Equal(
            [WorkflowState.NewName, "Backlog", "In Progress", "Done", WorkflowState.ClosedName],
            Names(states));
    }

    /// <summary>
    /// A column can display a state under a different label, and it is the state that belongs in
    /// the workflow. Seeding the label instead would produce a workflow whose states no column
    /// maps to.
    /// </summary>
    [Fact]
    public async Task A_columns_mapped_state_is_seeded_rather_than_its_label()
    {
        AddBoard(("Doing", "In Progress"));

        Assert.Contains("In Progress", Names(await NewService().ListAsync(ProjectId, TaskType)));
    }

    /// <summary>
    /// Boards routinely have a "New" column, and the fixed states are already there. Seeding it
    /// again would put two states of the same name in one workflow.
    /// </summary>
    [Fact]
    public async Task Columns_matching_the_fixed_states_are_not_seeded_twice()
    {
        AddBoard(("New", null), ("Doing", null), ("closed", null));

        var names = Names(await NewService().ListAsync(ProjectId, TaskType));

        Assert.Equal([WorkflowState.NewName, "Doing", WorkflowState.ClosedName], names);
    }

    /// <summary>
    /// Two boards in one project commonly share column names, and the workflow is per project.
    /// </summary>
    [Fact]
    public async Task A_state_appearing_on_two_boards_is_seeded_once()
    {
        AddBoard(("Doing", null));
        AddBoard(("Doing", null), ("Review", null));

        var names = Names(await NewService().ListAsync(ProjectId, TaskType));

        Assert.Equal([WorkflowState.NewName, "Doing", "Review", WorkflowState.ClosedName], names);
    }

    [Fact]
    public async Task Blank_column_names_are_skipped()
    {
        AddBoard(("Doing", null), ("   ", null));

        Assert.Equal(
            [WorkflowState.NewName, "Doing", WorkflowState.ClosedName],
            Names(await NewService().ListAsync(ProjectId, TaskType)));
    }

    /// <summary>
    /// Seeding happens once. If a later read re-ran it, adding a board column would silently
    /// rewrite a workflow an admin had since edited.
    /// </summary>
    [Fact]
    public async Task Reading_twice_does_not_seed_twice()
    {
        AddBoard(("Doing", null));
        var svc = NewService();

        var first = Names(await svc.ListAsync(ProjectId, TaskType));
        AddBoard(("Added Later", null));
        var second = Names(await svc.ListAsync(ProjectId, TaskType));

        Assert.Equal(first, second);
        Assert.DoesNotContain("Added Later", second);
    }

    /// <summary>
    /// Workflows are per card type, so a bug type can have review states a task type does not.
    /// </summary>
    [Fact]
    public async Task Each_card_type_gets_its_own_workflow()
    {
        AddBoard(("Doing", null));
        var svc = NewService();

        await svc.ListAsync(ProjectId, TaskType);
        await svc.AddAsync(ProjectId, new CreateWorkflowStateDto { CardType = TaskType, Name = "Blocked" });

        var bugStates = Names(await svc.ListAsync(ProjectId, (int)CardType.Bug));

        Assert.DoesNotContain("Blocked", bugStates);
    }

    // ---- adding ------------------------------------------------------------------------------

    [Fact]
    public async Task An_added_state_lands_between_the_fixed_ones()
    {
        var svc = NewService();
        await svc.AddAsync(ProjectId, new CreateWorkflowStateDto { CardType = TaskType, Name = "Review" });

        Assert.Equal(
            [WorkflowState.NewName, "Review", WorkflowState.ClosedName],
            Names(await svc.ListAsync(ProjectId, TaskType)));
    }

    [Fact]
    public async Task Added_states_keep_the_order_they_were_added_in()
    {
        var svc = NewService();
        await svc.AddAsync(ProjectId, new CreateWorkflowStateDto { CardType = TaskType, Name = "First" });
        await svc.AddAsync(ProjectId, new CreateWorkflowStateDto { CardType = TaskType, Name = "Second" });

        Assert.Equal(
            [WorkflowState.NewName, "First", "Second", WorkflowState.ClosedName],
            Names(await svc.ListAsync(ProjectId, TaskType)));
    }

    [Fact]
    public async Task A_state_name_is_trimmed()
    {
        var svc = NewService();
        await svc.AddAsync(ProjectId, new CreateWorkflowStateDto { CardType = TaskType, Name = "  Review  " });

        Assert.Contains("Review", Names(await svc.ListAsync(ProjectId, TaskType)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_state_needs_a_name(string name)
    {
        var svc = NewService();

        var refused = await Assert.ThrowsAsync<ApiErrorException>(
            () => svc.AddAsync(ProjectId, new CreateWorkflowStateDto { CardType = TaskType, Name = name }));

        Assert.Equal("workflows.stateNameRequired", refused.Error.Code);
    }

    /// <summary>
    /// The fixed states are structural: "Closed" is how completion is recorded, so a second state
    /// by that name would make "is this card done?" ambiguous.
    /// </summary>
    [Theory]
    [InlineData("New")]
    [InlineData("Closed")]
    [InlineData("cLoSeD")]
    public async Task The_fixed_state_names_are_reserved(string name)
    {
        var svc = NewService();

        var refused = await Assert.ThrowsAsync<ApiErrorException>(
            () => svc.AddAsync(ProjectId, new CreateWorkflowStateDto { CardType = TaskType, Name = name }));

        Assert.Equal("workflows.builtInStateName", refused.Error.Code);
    }

    [Fact]
    public async Task A_duplicate_state_name_is_refused_regardless_of_case()
    {
        var svc = NewService();
        await svc.AddAsync(ProjectId, new CreateWorkflowStateDto { CardType = TaskType, Name = "Review" });

        var refused = await Assert.ThrowsAsync<ApiErrorException>(
            () => svc.AddAsync(ProjectId, new CreateWorkflowStateDto { CardType = TaskType, Name = "REVIEW" }));

        Assert.Equal("workflows.stateExists", refused.Error.Code);
        Assert.Equal("REVIEW", refused.Error.Args["name"]);
    }

    /// <summary>
    /// Adding to a workflow nobody has read yet must seed it first, or the new state would arrive
    /// in an empty workflow with no "New" or "Closed" around it.
    /// </summary>
    [Fact]
    public async Task Adding_to_an_unread_workflow_seeds_it_first()
    {
        AddBoard(("Doing", null));
        var svc = NewService();

        await svc.AddAsync(ProjectId, new CreateWorkflowStateDto { CardType = TaskType, Name = "Review" });

        Assert.Equal(
            [WorkflowState.NewName, "Doing", "Review", WorkflowState.ClosedName],
            Names(await svc.ListAsync(ProjectId, TaskType)));
    }

    // ---- deleting ----------------------------------------------------------------------------

    [Fact]
    public async Task An_intermediate_state_can_be_deleted()
    {
        var svc = NewService();
        var added = await svc.AddAsync(ProjectId, new CreateWorkflowStateDto { CardType = TaskType, Name = "Review" });

        Assert.True(await svc.DeleteAsync(ProjectId, added!.Id));
        Assert.DoesNotContain("Review", Names(await svc.ListAsync(ProjectId, TaskType)));
    }

    [Fact]
    public async Task A_fixed_state_cannot_be_deleted()
    {
        var svc = NewService();
        var closed = (await svc.ListAsync(ProjectId, TaskType)).Single(s => s.Name == WorkflowState.ClosedName);

        Assert.False(await svc.DeleteAsync(ProjectId, closed.Id));
        Assert.Contains(WorkflowState.ClosedName, Names(await svc.ListAsync(ProjectId, TaskType)));
    }

    /// <summary>
    /// The project id is the authorization boundary the controller checked, so the service must
    /// verify the state actually belongs to it. Without this, an admin of any project could delete
    /// a state out of any other project by id.
    /// </summary>
    [Fact]
    public async Task A_state_cannot_be_deleted_through_another_projects_id()
    {
        var svc = NewService();
        var mine = await svc.AddAsync(ProjectId, new CreateWorkflowStateDto { CardType = TaskType, Name = "Review" });

        Assert.False(await svc.DeleteAsync(ProjectId + 1, mine!.Id));
        Assert.Contains("Review", Names(await svc.ListAsync(ProjectId, TaskType)));
    }

    [Fact]
    public async Task Deleting_a_state_that_does_not_exist_reports_failure()
        => Assert.False(await NewService().DeleteAsync(ProjectId, 9999));

    /// <summary>
    /// Cards store the state NAME, not its id, so removing a state leaves them intact and
    /// orphaned rather than pointing at nothing.
    /// </summary>
    [Fact]
    public async Task Deleting_a_state_leaves_the_cards_that_were_in_it_alone()
    {
        var svc = NewService();
        var review = await svc.AddAsync(ProjectId, new CreateWorkflowStateDto { CardType = TaskType, Name = "Review" });
        _db.Cards.Add(new Card
        {
            ProjectId = ProjectId,
            Title = "Stranded",
            State = "Review",
            CreatedByName = "tester",
        });
        _db.SaveChanges();

        await svc.DeleteAsync(ProjectId, review!.Id);

        Assert.Equal("Review", _db.Cards.Single().State);
    }
}
