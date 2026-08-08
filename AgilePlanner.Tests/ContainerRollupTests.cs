using AgilePlanner.ApiService.Repositories;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// The batched container roll-ups behind the Sprints and Epics browse pages
/// (Specs/SprintsPage.md, Specs/EpicsPage.md). These pin the membership rules, because the numbers
/// they produce are a progress bar someone will trust without checking.
/// </summary>
public class ContainerRollupTests : IDisposable
{
    private const long ProjectId = 1;
    private const long OtherProject = 2;

    // Arbitrary non-zero ids: the roll-up reads a type's CAPABILITY FLAGS, never its id, so the
    // real built-in values would add nothing. (Non-zero also matters — EF treats a 0 key as unset
    // and generates one, and CardType.Task really is 0.)
    private const long TaskType = 10;
    private const long EpicType = 11;
    private const long MilestoneType = 12;
    private const long SubtaskType = 13;
    private const long CustomContainerType = 900;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public ContainerRollupTests()
    {
        // Task carries CanContainChildren exactly as the real seed does — that is the trap.
        _db.CardTypeDefinitions.AddRange(
            Type(TaskType, "Task", CardTypeKind.WorkItem, canContain: true),
            Type(EpicType, "Epic", CardTypeKind.Container, canContain: true),
            Type(MilestoneType, "Milestone", CardTypeKind.Marker, canContain: false),
            Type(SubtaskType, "Subtask", CardTypeKind.WorkItem, canContain: false),
            Type(CustomContainerType, "Initiative", CardTypeKind.Container, canContain: true));
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    /// <summary>
    /// Mirrors the seeded built-ins, including the detail that caused a shipped bug: the built-in
    /// <b>Task</b> sets <c>CanContainChildren</c> (tasks host subtasks) while its KIND is WorkItem.
    /// Anything gating on that flag treats every task as a container.
    /// </summary>
    private static CardTypeDefinition Type(long id, string name, CardTypeKind kind, bool canContain) => new()
    {
        Id = id,
        Name = name,
        Color = "#888888",
        Kind = kind,
        CanContainChildren = canContain,
        TimelineMarker = kind == CardTypeKind.Marker,
        Schedulable = kind == CardTypeKind.WorkItem,
    };

    private Card AddCard(
        long typeId = TaskType,
        long? epicId = null,
        long? sprintId = null,
        long? parentId = null,
        int? points = null,
        bool done = false,
        long projectId = ProjectId,
        bool deleted = false)
    {
        var card = new Card
        {
            ProjectId = projectId,
            CardTypeId = typeId,
            EpicId = epicId,
            SprintId = sprintId,
            ParentId = parentId,
            StoryPoints = points,
            CompletedAt = done ? DateTime.UtcNow : null,
            IsDeleted = deleted,
            Title = "card",
            State = done ? "Closed" : "New",
            CreatedByName = "tester",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        _db.Cards.Add(card);
        _db.SaveChanges();
        return card;
    }

    private CardRepository Repo() => new(_db);

    // ---- Sprint roll-ups ----

    [Fact]
    public async Task A_sprint_counts_its_items_points_and_completed_points()
    {
        AddCard(sprintId: 7, points: 5, done: true);
        AddCard(sprintId: 7, points: 3);
        AddCard(sprintId: 7, points: null); // unestimated items count as items, not points

        var rollup = (await Repo().GetSprintRollupsAsync(ProjectId))[7];

        Assert.Equal(3, rollup.ItemCount);
        Assert.Equal(8, rollup.TotalPoints);
        Assert.Equal(5, rollup.DonePoints);
    }

    [Fact]
    public async Task An_empty_sprint_is_simply_absent()
    {
        AddCard(sprintId: 7, points: 1);

        // Callers read "absent" as empty; materialising a row per empty sprint would mean the query
        // has to know about sprints at all, which it deliberately doesn't.
        Assert.False((await Repo().GetSprintRollupsAsync(ProjectId)).ContainsKey(99));
    }

    [Fact]
    public async Task Deleted_cards_and_other_projects_cards_are_excluded()
    {
        AddCard(sprintId: 7, points: 5);
        AddCard(sprintId: 7, points: 100, deleted: true);
        AddCard(sprintId: 7, points: 100, projectId: OtherProject);

        var rollup = (await Repo().GetSprintRollupsAsync(ProjectId))[7];

        Assert.Equal(1, rollup.ItemCount);
        Assert.Equal(5, rollup.TotalPoints);
    }

    // ---- Epic roll-ups ----

    [Fact]
    public async Task An_epic_counts_the_work_assigned_to_it()
    {
        var epic = AddCard(EpicType);
        AddCard(epicId: epic.Id, points: 5, done: true);
        AddCard(epicId: epic.Id, points: 8);

        var rollup = (await Repo().GetEpicRollupsAsync(ProjectId))[epic.Id];

        Assert.Equal(2, rollup.ItemCount);
        Assert.Equal(13, rollup.TotalPoints);
        Assert.Equal(5, rollup.DonePoints);
    }

    [Fact]
    public async Task Work_with_no_epic_lands_in_the_zero_bucket()
    {
        // The "no epic" bucket, from the same grouping as the epic rows — so the two can never
        // disagree about the project's totals.
        AddCard(points: 4);
        AddCard(points: 6, done: true);

        var rollup = (await Repo().GetEpicRollupsAsync(ProjectId))[0];

        Assert.Equal(2, rollup.ItemCount);
        Assert.Equal(10, rollup.TotalPoints);
        Assert.Equal(6, rollup.DonePoints);
    }

    [Fact]
    public async Task Subtasks_are_not_counted_anywhere()
    {
        // The decision Specs/EpicsPage.md left open. Subtasks carry no EpicId, so counting them as
        // work would dump every one into the "no epic" bucket and report work as homeless when it
        // belongs to its parent — and where the parent is estimated, double-count its breakdown
        // against it.
        var epic = AddCard(EpicType);
        var parent = AddCard(epicId: epic.Id, points: 8);
        AddCard(SubtaskType, parentId: parent.Id, points: 3);
        AddCard(SubtaskType, parentId: parent.Id, points: 5, done: true);

        var rollups = await Repo().GetEpicRollupsAsync(ProjectId);

        Assert.Equal(1, rollups[epic.Id].ItemCount);
        Assert.Equal(8, rollups[epic.Id].TotalPoints);
        Assert.False(rollups.ContainsKey(0)); // the subtasks did NOT become homeless work
    }

    [Fact]
    public async Task Containers_and_markers_are_not_counted_as_work()
    {
        // An epic's progress is its work; folding a nested container in would mix a roll-up into a
        // roll-up, and a milestone is a dated marker rather than something to burn down.
        var epic = AddCard(EpicType);
        AddCard(epicId: epic.Id, points: 5);
        AddCard(MilestoneType, epicId: epic.Id, points: 100);
        AddCard(CustomContainerType, points: 100);

        var rollups = await Repo().GetEpicRollupsAsync(ProjectId);

        Assert.Equal(1, rollups[epic.Id].ItemCount);
        Assert.Equal(5, rollups[epic.Id].TotalPoints);
        Assert.False(rollups.ContainsKey(0)); // the loose container isn't homeless work either
    }

    [Fact]
    public async Task Tasks_count_as_work_even_though_they_can_hold_subtasks()
    {
        // The shipped bug, from both ends. The built-in Task sets CanContainChildren so it can host
        // subtasks; gating on that flag made every task a "container", so a project with 100 tasks
        // reported 100 epics — and the same predicate, inverted, excluded every task from the
        // roll-ups, so epic progress counted only bugs and stories.
        var epic = AddCard(EpicType);
        AddCard(TaskType, epicId: epic.Id, points: 5, done: true);
        AddCard(TaskType, epicId: epic.Id, points: 3);

        var rollups = await Repo().GetEpicRollupsAsync(ProjectId);

        Assert.Equal(2, rollups[epic.Id].ItemCount);
        Assert.Equal(8, rollups[epic.Id].TotalPoints);
        Assert.Equal(5, rollups[epic.Id].DonePoints);
        // And a task is not itself a bucket work can be filed under.
        Assert.False(rollups.ContainsKey(0));
    }

    [Fact]
    public async Task A_custom_container_types_work_rolls_up_like_an_epics()
    {
        // The bug this endpoint exists to fix: gating on the built-in Epic enum made custom
        // container types invisible, though they hold children and roll up completion.
        var initiative = AddCard(CustomContainerType);
        AddCard(epicId: initiative.Id, points: 7, done: true);

        var rollup = (await Repo().GetEpicRollupsAsync(ProjectId))[initiative.Id];

        Assert.Equal(1, rollup.ItemCount);
        Assert.Equal(7, rollup.DonePoints);
    }
}
