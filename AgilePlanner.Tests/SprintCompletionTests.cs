using AgilePlanner.PluginSdk;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// Closing a sprint, and the roll-ups the sprint list is drawn from.
/// </summary>
/// <remarks>
/// Completing a sprint is the one operation in the service that moves other people's work: it
/// stamps the committed total, then sweeps every unfinished card off the sprint and back to the
/// backlog. Both halves are irreversible in practice. The commitment is what velocity is measured
/// against for the rest of the project's life, and a card swept when it should not have been has
/// lost its board position with nothing recording where it was.
///
/// None of it is enforced by a constraint - it is four field assignments and a filter, which is
/// exactly the kind of code that survives a careless edit and reports nothing.
/// </remarks>
public class SprintCompletionTests : IDisposable
{
    private const long ProjectId = 1;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    private SprintService NewService(params ICardLifecycleHook[] cardHooks) => new(
        new SprintRepository(_db),
        new CardRepository(_db),
        new SprintScopeEventRepository(_db),
        CardServiceHarness.Changes(_db, cardHooks),
        new PlannerTransaction(_db),
        // Real dispatcher with no hooks registered: RaiseAsync becomes a no-op, which is what a
        // core test wants. The hook path itself is covered by EntityLifecycleTests.
        new EntityLifecycle([], new PluginGate(_db), TestNotices.Buffer(), NullLogger<EntityLifecycle>.Instance),
        TestNotices.Buffer(),
        new ChangeOrigin(_db),
        TestMapper.Instance,
        NullLogger<SprintService>.Instance);

    private Sprint AddSprint(SprintStatus status = SprintStatus.Active, bool active = true)
    {
        var sprint = new Sprint
        {
            ProjectId = ProjectId,
            Name = "Sprint 1",
            Status = status,
            IsActive = active,
            CreatedByName = "tester",
        };
        _db.Set<Sprint>().Add(sprint);
        _db.SaveChanges();
        return sprint;
    }

    /// <summary>
    /// A card on a sprint, sitting in a column and a swimlane. <paramref name="points"/> is its
    /// estimate; a card with <paramref name="done"/> set carries a completion stamp.
    /// </summary>
    private Card AddCard(long? sprintId, int? points = null, bool done = false, long projectId = ProjectId)
    {
        var card = new Card
        {
            ProjectId = projectId,
            Title = done ? "Finished" : "Unfinished",
            SprintId = sprintId,
            ColumnId = 7,
            SwimlaneId = 8,
            StoryPoints = points,
            CompletedAt = done ? DateTime.UtcNow : null,
            CreatedByName = "tester",
        };
        _db.Cards.Add(card);
        _db.SaveChanges();
        return card;
    }

    private Card Reload(Card card) => _db.Cards.Single(c => c.Id == card.Id);

    // ---- completing --------------------------------------------------------------------------

    /// <summary>
    /// A card handed back to the backlog changed, and a plugin that follows cards hears of it as
    /// it would of any other change. It is not a change to the sprint's scope: the sprint is over.
    /// </summary>
    [Fact]
    public async Task Handing_unfinished_work_back_tells_plugins_and_is_not_a_change_of_scope()
    {
        var sprint = AddSprint();
        var unfinished = AddCard(sprint.Id);
        AddCard(sprint.Id, done: true);
        var plugin = new RecordingCardHook();

        await NewService(plugin).CompleteAsync(sprint.Id);

        var told = Assert.Single(plugin.Seen);
        Assert.Equal((CardLifecycleEvent.Updated, unfinished.Id), (told.Event, told.CardId));
        Assert.Empty(_db.SprintScopeEvents);
    }

    [Fact]
    public async Task Completing_a_sprint_marks_it_completed_and_inactive()
    {
        var sprint = AddSprint();

        var dto = await NewService().CompleteAsync(sprint.Id);

        Assert.NotNull(dto);
        Assert.Equal((int)SprintStatus.Completed, dto.Status);
        Assert.False(dto.IsActive);
        Assert.NotNull(_db.Set<Sprint>().Single().CompletedAt);
    }

    /// <summary>
    /// The commitment is the sprint's whole contents at the moment it closed, finished work
    /// included. Counting only what was left would report every sprint as having committed to
    /// whatever it failed to do.
    /// </summary>
    [Fact]
    public async Task The_committed_total_covers_finished_and_unfinished_work_alike()
    {
        var sprint = AddSprint();
        AddCard(sprint.Id, points: 3, done: true);
        AddCard(sprint.Id, points: 5);

        await NewService().CompleteAsync(sprint.Id);

        Assert.Equal(8, _db.Set<Sprint>().Single().CommittedPoints);
    }

    [Fact]
    public async Task Unestimated_cards_contribute_nothing_to_the_commitment()
    {
        var sprint = AddSprint();
        AddCard(sprint.Id, points: null);
        AddCard(sprint.Id, points: 2);

        await NewService().CompleteAsync(sprint.Id);

        Assert.Equal(2, _db.Set<Sprint>().Single().CommittedPoints);
    }

    /// <summary>
    /// Unfinished work returns to the backlog to be re-planned, which means leaving the sprint AND
    /// its board position: a card that kept a column id would be drawn onto the next sprint's board
    /// in a column belonging to the old one.
    /// </summary>
    [Fact]
    public async Task Unfinished_cards_are_returned_to_the_backlog()
    {
        var sprint = AddSprint();
        var carried = AddCard(sprint.Id, points: 5);

        await NewService().CompleteAsync(sprint.Id);

        var after = Reload(carried);
        Assert.Null(after.SprintId);
        Assert.Null(after.ColumnId);
        Assert.Null(after.SwimlaneId);
    }

    /// <summary>
    /// Finished cards stay put. They are what the sprint report is made of, and a completed sprint
    /// that had swept its own results would report zero done.
    /// </summary>
    [Fact]
    public async Task Finished_cards_stay_on_the_completed_sprint()
    {
        var sprint = AddSprint();
        var finished = AddCard(sprint.Id, points: 3, done: true);

        await NewService().CompleteAsync(sprint.Id);

        var after = Reload(finished);
        Assert.Equal(sprint.Id, after.SprintId);
        Assert.Equal(7, after.ColumnId);
    }

    /// <summary>
    /// The sweep is scoped to the sprint being closed.
    /// </summary>
    [Fact]
    public async Task Cards_on_another_sprint_are_untouched()
    {
        var closing = AddSprint();
        var other = AddSprint();
        var elsewhere = AddCard(other.Id, points: 5);

        await NewService().CompleteAsync(closing.Id);

        Assert.Equal(other.Id, Reload(elsewhere).SprintId);
    }

    [Fact]
    public async Task Backlog_cards_are_untouched()
    {
        var sprint = AddSprint();
        var backlog = AddCard(sprintId: null, points: 5);

        await NewService().CompleteAsync(sprint.Id);

        Assert.Equal(7, Reload(backlog).ColumnId);
    }

    [Fact]
    public async Task Completing_a_sprint_that_does_not_exist_reports_nothing()
        => Assert.Null(await NewService().CompleteAsync(9999));

    [Fact]
    public async Task Completing_an_empty_sprint_commits_zero()
    {
        var sprint = AddSprint();

        await NewService().CompleteAsync(sprint.Id);

        Assert.Equal(0, _db.Set<Sprint>().Single().CommittedPoints);
    }

    // ---- the listing roll-ups ------------------------------------------------------------------

    /// <summary>
    /// The progress bar on the sprint list. It is computed in one grouped query rather than by
    /// loading each sprint's cards, which is the whole reason it is worth a test: the counts and
    /// the totals are four separate aggregates that have to agree with each other.
    /// </summary>
    [Fact]
    public async Task The_listing_reports_item_and_point_progress_per_sprint()
    {
        var sprint = AddSprint();
        AddCard(sprint.Id, points: 3, done: true);
        AddCard(sprint.Id, points: 5);
        AddCard(sprint.Id, points: null, done: true);

        var listed = (await NewService().GetByProjectAsync(ProjectId)).Single();

        Assert.Equal(3, listed.ItemCount);
        Assert.Equal(2, listed.DoneItemCount);
        Assert.Equal(8, listed.TotalPoints);
        Assert.Equal(3, listed.DonePoints);
    }

    [Fact]
    public async Task A_sprint_with_no_cards_reports_zeroes_rather_than_being_omitted()
    {
        AddSprint();

        var listed = (await NewService().GetByProjectAsync(ProjectId)).Single();

        Assert.Equal(0, listed.ItemCount);
        Assert.Equal(0, listed.TotalPoints);
    }

    /// <summary>
    /// Deleted cards are archived rather than removed, so they are still rows. A roll-up that
    /// counted them would show a sprint as bigger than its board.
    /// </summary>
    [Fact]
    public async Task Archived_cards_are_left_out_of_the_roll_up()
    {
        var sprint = AddSprint();
        AddCard(sprint.Id, points: 3);
        var deleted = AddCard(sprint.Id, points: 5);
        deleted.IsDeleted = true;
        _db.SaveChanges();

        var listed = (await NewService().GetByProjectAsync(ProjectId)).Single();

        Assert.Equal(1, listed.ItemCount);
        Assert.Equal(3, listed.TotalPoints);
    }

    /// <summary>
    /// Roll-ups are per project, and card ids are global. Another project's cards must not be able
    /// to inflate this one's numbers.
    /// </summary>
    [Fact]
    public async Task Another_projects_cards_do_not_reach_this_projects_roll_up()
    {
        var sprint = AddSprint();
        AddCard(sprint.Id, points: 3);
        AddCard(sprint.Id, points: 100, projectId: ProjectId + 1);

        var listed = (await NewService().GetByProjectAsync(ProjectId)).Single();

        Assert.Equal(1, listed.ItemCount);
        Assert.Equal(3, listed.TotalPoints);
    }
}
