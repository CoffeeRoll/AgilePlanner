using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// A card has one parent, set by every path through one rule (Specs/CardHierarchy.md, "One
/// parent"). These walk the hierarchy through the card service: nesting, custom containers, the
/// program boundary, refusals, the older field names, roll-up and the dates a container sets.
/// </summary>
public class CardParentTests : IDisposable
{
    private const long ProjectId = 1;
    private const long ProgramId = 2;
    private const long ChildProjectId = 3;
    private const long OtherProjectId = 4;
    private const long InitiativeType = 1000;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());
    private readonly CardService _cards;

    public CardParentTests()
    {
        _db.Projects.AddRange(
            new Project { Id = ProjectId, Name = "Planner", Key = "AGP", CreatedByName = "tester" },
            new Project { Id = ProgramId, Name = "Portfolio", Key = "PRG", Type = ProjectType.Program, CreatedByName = "tester" },
            new Project { Id = ChildProjectId, Name = "Child", Key = "CHD", ParentProjectId = ProgramId, CreatedByName = "tester" },
            new Project { Id = OtherProjectId, Name = "Elsewhere", Key = "ELS", CreatedByName = "tester" });
        _db.CardTypeDefinitions.Add(new CardTypeDefinition
        {
            Id = InitiativeType, ProjectId = ProjectId, Name = "Initiative", LevelId = BuiltInHierarchyLevels.EpicId,
            RollUpCompletion = true,
        });
        _db.SaveChanges();
        _cards = CardServiceHarness.Build(_db);
    }

    public void Dispose() => _db.Dispose();

    private Task<CardDto> AddAsync(long typeId, long? parentId = null, long projectId = ProjectId,
        DateTime? start = null, DateTime? due = null) =>
        _cards.AddAsync(new CreateCardDto
        {
            ProjectId = projectId, Title = $"Card {typeId}", Type = (int)typeId, ParentId = parentId,
            StartDate = start, DueDate = due,
        }, "tester");

    private static readonly long Feature = BuiltInCardTypes.FeatureContainerId;

    [Fact]
    public async Task A_story_goes_in_a_feature_in_an_epic()
    {
        var epic = await AddAsync((long)CardType.Epic);
        var feature = await AddAsync(Feature, epic.Id);
        var story = await AddAsync((long)CardType.Story, feature.Id);

        Assert.Equal(epic.Id, feature.ParentId);
        Assert.Equal(feature.Id, story.ParentId);
        Assert.Equal(feature.Title, story.ParentTitle);
    }

    /// <summary>
    /// The bug this design came from: a custom container dropped every card put in it.
    /// </summary>
    [Fact]
    public async Task A_custom_container_holds_cards()
    {
        var initiative = await AddAsync(InitiativeType);
        var task = await AddAsync((long)CardType.Task, initiative.Id);

        Assert.Equal(initiative.Id, task.ParentId);
        Assert.Equal(initiative.Id, task.EpicId);
    }

    [Fact]
    public async Task A_pair_the_hierarchy_does_not_allow_is_refused_and_names_both_types()
    {
        var feature = await AddAsync(Feature);
        var epic = await AddAsync((long)CardType.Epic);

        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => _cards.AssignToParentAsync(epic.Id, feature.Id));

        Assert.Equal("cards.cannotParent", refused.Error.Code);
        Assert.Equal("Epic", refused.Error.Args["child"]);
        Assert.Equal("Feature", refused.Error.Args["parent"]);
    }

    [Fact]
    public async Task Work_holds_no_cards()
    {
        var task = await AddAsync((long)CardType.Task);

        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => AddAsync((long)CardType.Bug, task.Id));

        Assert.Equal("cards.cannotParent", refused.Error.Code);
    }

    [Fact]
    public async Task A_parent_in_an_unrelated_project_is_refused()
    {
        var elsewhere = await AddAsync((long)CardType.Epic, projectId: OtherProjectId);

        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => AddAsync((long)CardType.Task, elsewhere.Id));

        Assert.Equal("cards.parentInAnotherProject", refused.Error.Code);
    }

    [Fact]
    public async Task An_epic_of_a_child_project_goes_under_a_program_epic_and_a_feature_does_not()
    {
        var programEpic = await AddAsync((long)CardType.ProgramEpic, projectId: ProgramId);
        var epic = await AddAsync((long)CardType.Epic, programEpic.Id, ChildProjectId);

        Assert.Equal(programEpic.Id, epic.ParentId);
        Assert.Equal(programEpic.Id, epic.ProgramEpicId);
        Assert.Null(epic.EpicId);

        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => AddAsync(Feature, programEpic.Id, ChildProjectId));
        Assert.Equal("cards.cannotParent", refused.Error.Code);
    }

    /// <summary>
    /// A whole-card save drops a parent that went while the editor was open; asking for one
    /// directly is refused, since that parent was the whole request.
    /// </summary>
    [Fact]
    public async Task A_parent_that_is_gone_is_dropped_by_a_save_and_refused_by_an_assignment()
    {
        var epic = await AddAsync((long)CardType.Epic);
        var task = await AddAsync((long)CardType.Task);
        await _cards.DeleteAsync(epic.Id);

        var saved = await AddAsync((long)CardType.Task, epic.Id);
        Assert.Null(saved.ParentId);

        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => _cards.AssignToParentAsync(task.Id, epic.Id));
        Assert.Equal("cards.parentNotFound", refused.Error.Code);
    }

    [Fact]
    public async Task The_older_names_still_set_the_parent()
    {
        var epic = await AddAsync((long)CardType.Epic);
        var programEpic = await AddAsync((long)CardType.ProgramEpic, projectId: ProgramId);

        var task = await _cards.AddAsync(new CreateCardDto
        {
            ProjectId = ProjectId, Title = "Task", Type = (int)CardType.Task, EpicId = epic.Id,
        }, "tester");
        var childEpic = await AddAsync((long)CardType.Epic, projectId: ChildProjectId);
        var moved = await _cards.UpdateAsync(childEpic.Id, new UpdateCardDto
        {
            Title = childEpic.Title, Type = childEpic.Type, State = childEpic.State, ProgramEpicId = programEpic.Id,
        });

        Assert.Equal(epic.Id, task.ParentId);
        Assert.Equal(programEpic.Id, moved!.ParentId);
    }

    [Fact]
    public async Task Closing_the_last_story_closes_its_feature_and_then_its_epic()
    {
        var epic = await AddAsync((long)CardType.Epic);
        var feature = await AddAsync(Feature, epic.Id);
        var story = await AddAsync((long)CardType.Story, feature.Id);

        await _cards.SetStateAsync(story.Id, WorkflowState.ClosedName);

        Assert.Equal(WorkflowState.ClosedName, (await _cards.GetDtoAsync(feature.Id))!.State);
        Assert.Equal(WorkflowState.ClosedName, (await _cards.GetDtoAsync(epic.Id))!.State);
    }

    /// <summary>
    /// A program epic holds its children to its dates: they default from it, and a child's own
    /// dates must fall inside.
    /// </summary>
    [Fact]
    public async Task A_parent_that_holds_its_children_to_its_dates_fills_them_in_and_refuses_one_outside()
    {
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var due = new DateTime(2026, 3, 31, 0, 0, 0, DateTimeKind.Utc);
        var programEpic = await AddAsync((long)CardType.ProgramEpic, projectId: ProgramId, start: start, due: due);

        var inside = await AddAsync((long)CardType.Epic, programEpic.Id, ChildProjectId);
        Assert.Equal((start, due), (inside.StartDate, inside.DueDate));

        var refused = await Assert.ThrowsAsync<ApiErrorException>(() =>
            AddAsync((long)CardType.Epic, programEpic.Id, ChildProjectId, due: due.AddDays(1)));
        Assert.Equal("cards.outsideParentDates", refused.Error.Code);
    }

    /// <summary>
    /// Changing what a container may hold is forward-only: what it already holds stays, and can
    /// still be saved.
    /// </summary>
    [Fact]
    public async Task A_card_under_a_parent_that_no_longer_allows_it_can_still_be_saved()
    {
        var initiative = await AddAsync(InitiativeType);
        var task = await AddAsync((long)CardType.Task, initiative.Id);
        _db.CardTypeAllowedChildren.Add(new CardTypeAllowedChild { ParentTypeId = InitiativeType, ChildTypeId = Feature });
        _db.SaveChanges();
        var fresh = CardServiceHarness.Build(_db);

        var saved = await fresh.UpdateAsync(task.Id, new UpdateCardDto
        {
            Title = "Renamed", Type = task.Type, State = task.State, ParentId = initiative.Id,
        });

        Assert.Equal(initiative.Id, saved!.ParentId);
        var refused = await Assert.ThrowsAsync<ApiErrorException>(() =>
            fresh.AddAsync(new CreateCardDto { ProjectId = ProjectId, Title = "New", Type = (int)CardType.Task, ParentId = initiative.Id }, "tester"));
        Assert.Equal("cards.cannotParent", refused.Error.Code);
    }

    /// <summary>
    /// Deleting a container leaves the cards under it, which used to be true only of epics: the
    /// subtask cascade that removed a task's subtasks is gone.
    /// </summary>
    [Fact]
    public async Task Deleting_a_container_leaves_what_is_under_it()
    {
        var epic = await AddAsync((long)CardType.Epic);
        var task = await AddAsync((long)CardType.Task, epic.Id);

        await _cards.DeleteAsync(epic.Id);

        Assert.NotNull(await _cards.GetDtoAsync(task.Id));
    }
}
