using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services;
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
    // real built-in values would add nothing. (Non-zero also matters - EF treats a 0 key as unset
    // and generates one, and CardType.Task really is 0.)
    private const long TaskType = 10;
    private const long EpicType = 11;
    private const long MilestoneType = 12;
    private const long SubtaskType = 13;
    private const long CustomContainerType = 900;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public ContainerRollupTests()
    {
        // Task carries CanContainChildren exactly as the real seed does - that is the trap.
        _db.CardTypeDefinitions.AddRange(
            Type(TaskType, "Task", CardTypeKind.WorkItem),
            Type(EpicType, "Epic", CardTypeKind.Container),
            Type(MilestoneType, "Milestone", CardTypeKind.Marker),
            Type(SubtaskType, "Subtask", CardTypeKind.WorkItem),
            Type(CustomContainerType, "Initiative", CardTypeKind.Container));
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    /// <summary>
    /// Mirrors the seeded built-ins: work on the work level, a container above it, a marker on none.
    /// </summary>
    private static CardTypeDefinition Type(long id, string name, CardTypeKind kind) => new()
    {
        Id = id,
        Name = name,
        Color = "#888888",
        LevelId = kind switch
        {
            CardTypeKind.WorkItem => HierarchyLevel.WorkId,
            CardTypeKind.Container => BuiltInHierarchyLevels.EpicId,
            _ => null,
        },
        TimelineMarker = kind == CardTypeKind.Marker,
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
            ParentId = parentId ?? epicId,
            SprintId = sprintId,
            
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

    // ---- Container roll-ups ----

    private async Task<Dictionary<long, ContainerCounts>> RollupsAsync()
    {
        var catalog = new CardTypeCatalog(
            new CardTypeDefinitionRepository(_db), Repo(), new ProjectGraphCache(new ProjectRepository(_db)), TestMapper.Instance);
        var kinds = new List<(Card, CardTypeKind)>();
        foreach (var card in await Repo().GetByProjectAsync(ProjectId))
        {
            kinds.Add((card, (await catalog.ResolveAsync(card.CardTypeId)).Kind));
        }
        return ContainerProgress.Of(kinds);
    }

    private static (int, int, int, int) Counts(ContainerCounts c) => (c.ItemCount, c.DoneItemCount, c.TotalPoints, c.DonePoints);

    [Fact]
    public async Task An_epic_counts_the_work_assigned_to_it()
    {
        var epic = AddCard(EpicType);
        AddCard(epicId: epic.Id, points: 5, done: true);
        AddCard(epicId: epic.Id, points: 8);

        var rollup = (await RollupsAsync())[epic.Id];

        Assert.Equal(2, rollup.ItemCount);
        Assert.Equal(13, rollup.TotalPoints);
        Assert.Equal(5, rollup.DonePoints);
    }

    [Fact]
    public async Task Work_with_no_epic_lands_in_the_zero_bucket()
    {
        // The "no epic" bucket, from the same grouping as the epic rows - so the two can never
        // disagree about the project's totals.
        AddCard(points: 4);
        AddCard(points: 6, done: true);

        var rollup = (await RollupsAsync())[0];

        Assert.Equal(2, rollup.ItemCount);
        Assert.Equal(10, rollup.TotalPoints);
        Assert.Equal(6, rollup.DonePoints);
    }

    /// <summary>
    /// An epic counts the stories in its features as well as the ones put straight in it, and the
    /// feature counts its own: progress is the work under a container at any depth.
    /// </summary>
    [Fact]
    public async Task A_container_counts_the_work_under_it_at_any_depth()
    {
        var epic = AddCard(EpicType);
        var feature = AddCard(CustomContainerType, epicId: epic.Id);
        AddCard(epicId: feature.Id, points: 3, done: true);
        AddCard(epicId: feature.Id, points: 5);
        AddCard(epicId: epic.Id, points: 2);

        var rollups = await RollupsAsync();

        Assert.Equal((3, 1, 10, 3), Counts(rollups[epic.Id]));
        Assert.Equal((2, 1, 8, 3), Counts(rollups[feature.Id]));
        Assert.False(rollups.ContainsKey(0));
    }

    /// <summary>
    /// Work whose container was archived is under none, as everywhere else that container is gone.
    /// </summary>
    [Fact]
    public async Task Work_under_an_archived_container_lands_in_the_zero_bucket()
    {
        var epic = AddCard(EpicType, deleted: true);
        AddCard(epicId: epic.Id, points: 4);

        var rollups = await RollupsAsync();

        Assert.Equal(1, rollups[0].ItemCount);
        Assert.False(rollups.ContainsKey(epic.Id));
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

        var rollups = await RollupsAsync();

        Assert.Equal(1, rollups[epic.Id].ItemCount);
        Assert.Equal(5, rollups[epic.Id].TotalPoints);
        Assert.False(rollups.ContainsKey(0)); // the loose container isn't homeless work either
    }

    [Fact]
    public async Task Tasks_count_as_work()
    {
        // A shipped bug: when Task could hold subtasks, gating on "may hold children" made every
        // task a container, and excluded every task from the roll-ups.
        var epic = AddCard(EpicType);
        AddCard(TaskType, epicId: epic.Id, points: 5, done: true);
        AddCard(TaskType, epicId: epic.Id, points: 3);

        var rollups = await RollupsAsync();

        Assert.Equal(2, rollups[epic.Id].ItemCount);
        Assert.Equal(8, rollups[epic.Id].TotalPoints);
        Assert.Equal(5, rollups[epic.Id].DonePoints);
        // And a task is not itself a bucket work can be filed under.
        Assert.False(rollups.ContainsKey(0));
    }

    [Fact]
    public async Task A_custom_container_types_work_rolls_up_like_an_epics()
    {
        // Gating on the built-in Epic enum would make custom container types invisible here,
        // though they hold children and roll up completion.
        var initiative = AddCard(CustomContainerType);
        AddCard(epicId: initiative.Id, points: 7, done: true);

        var rollup = (await RollupsAsync())[initiative.Id];

        Assert.Equal(1, rollup.ItemCount);
        Assert.Equal(7, rollup.DonePoints);
    }
}
