using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// What an admin can change about a type: its level, scope and rules, the types a container holds,
/// whether it is retired, and whether a project hides it. A change that would strand cards is
/// refused; one to what a container holds is forward-only.
/// </summary>
public class CardTypeAuthoringTests : IDisposable
{
    private const long ProjectId = 1;
    private const long ChildProjectId = 2;
    private const long Initiative = 1000;
    private const long Spike = 1001;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());
    private int _number;

    public CardTypeAuthoringTests()
    {
        _db.Projects.AddRange(
            new Project { Id = ProjectId, Name = "Planner", Key = "AGP", CreatedByName = "tester" },
            new Project { Id = ChildProjectId, Name = "Child", Key = "CHD", ParentProjectId = ProjectId, CreatedByName = "tester" });
        _db.HierarchyLevels.AddRange(BuiltInHierarchyLevels.All.Select(l => new HierarchyLevel
        {
            Id = l.Id, Name = l.Name, NameKey = l.NameKey, Rank = l.Rank,
        }));
        _db.CardTypeDefinitions.AddRange(BuiltInCardTypes.Rows.Select(t => new CardTypeDefinition
        {
            Id = t.Id, Name = t.Name, NameKey = t.NameKey, Color = t.Color, IsBuiltIn = true, LevelId = t.LevelId,
            TimelineMarker = t.TimelineMarker, Scope = t.Scope, Plannable = t.Plannable, RollUpCompletion = t.RollUpCompletion,
            ChildrenWithinDates = t.ChildrenWithinDates, IsRetired = t.IsRetired, SortOrder = t.SortOrder,
        }));
        _db.CardTypeDefinitions.AddRange(
            new CardTypeDefinition { Id = Initiative, ProjectId = ProjectId, Name = "Initiative", LevelId = BuiltInHierarchyLevels.EpicId },
            new CardTypeDefinition { Id = Spike, ProjectId = ProjectId, Name = "Spike", LevelId = HierarchyLevel.WorkId });
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    private CardTypeCatalog Catalog() => new(
        new CardTypeDefinitionRepository(_db), new CardRepository(_db), new ProjectGraphCache(new ProjectRepository(_db)),
        TestMapper.Instance);

    private Card Add(long typeId, long? parentId = null)
    {
        var card = new Card
        {
            ProjectId = ProjectId, Number = ++_number, Title = $"Card {_number}", CardTypeId = typeId, ParentId = parentId,
            CreatedByName = "tester",
        };
        _db.Cards.Add(card);
        _db.SaveChanges();
        return card;
    }

    [Fact]
    public async Task An_edit_sets_what_it_names_and_leaves_the_rest()
    {
        var edited = await Catalog().UpdateAsync(ProjectId, Initiative, new UpsertCardTypeDto
        {
            Name = "Initiative", Scope = "Both", Plannable = true, ChildrenWithinDates = true,
            AllowedChildTypeIds = [BuiltInCardTypes.FeatureContainerId],
        });

        Assert.Equal("Both", edited!.Scope);
        Assert.True(edited.Plannable);
        Assert.True(edited.ChildrenWithinDates);
        Assert.Equal([BuiltInCardTypes.FeatureContainerId], edited.AllowedChildTypeIds);

        var renamed = await Catalog().UpdateAsync(ProjectId, Initiative, new UpsertCardTypeDto { Name = "Theme" });
        Assert.Equal("Theme", renamed!.Name);
        Assert.True(renamed.Plannable);
        Assert.Equal("Both", renamed.Scope);
        Assert.Equal([BuiltInCardTypes.FeatureContainerId], renamed.AllowedChildTypeIds);
    }

    [Fact]
    public async Task A_retired_type_is_listed_as_retired()
    {
        await Catalog().UpdateAsync(ProjectId, Spike, new UpsertCardTypeDto { Name = "Spike", IsRetired = true });

        Assert.True((await Catalog().GetForProjectAsync(ProjectId)).Single(t => t.Type == Spike).IsRetired);
    }

    [Fact]
    public async Task A_type_with_no_cards_moves_to_any_level()
    {
        var moved = await Catalog().UpdateAsync(ProjectId, Spike, new UpsertCardTypeDto { Name = "Spike", LevelId = BuiltInHierarchyLevels.FeatureId });

        Assert.Equal("Container", moved!.Kind);
        Assert.Equal(1, moved.Level);
    }

    /// <summary>
    /// Work turned into a container would leave every board and sprint it is on.
    /// </summary>
    [Fact]
    public async Task Work_with_cards_cannot_become_a_container()
    {
        Add(Spike);

        var refused = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Catalog().UpdateAsync(ProjectId, Spike, new UpsertCardTypeDto { Name = "Spike", LevelId = BuiltInHierarchyLevels.FeatureId }));

        Assert.Equal("cardTypes.kindChangeMovesCards", refused.Error.Code);
    }

    /// <summary>
    /// An initiative holding a feature cannot move down to the Feature level: its feature would sit
    /// under a parent no higher than itself.
    /// </summary>
    [Fact]
    public async Task A_container_cannot_move_to_a_level_its_children_or_parent_no_longer_fit()
    {
        var initiative = Add(Initiative);
        Add(BuiltInCardTypes.FeatureContainerId, initiative.Id);

        var refused = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Catalog().UpdateAsync(ProjectId, Initiative, new UpsertCardTypeDto { Name = "Initiative", LevelId = BuiltInHierarchyLevels.FeatureId }));

        Assert.Equal("cardTypes.levelBreaksPairs", refused.Error.Code);
        Assert.Equal(1, refused.Error.Args["count"]);

        var up = await Catalog().UpdateAsync(ProjectId, Initiative, new UpsertCardTypeDto { Name = "Initiative", LevelId = BuiltInHierarchyLevels.ProgramEpicId });
        Assert.Equal(3, up!.Level);
    }

    [Fact]
    public async Task A_system_admin_edits_a_built_in_and_a_rename_drops_its_translation()
    {
        var edited = await Catalog().UpdateBuiltInAsync((long)CardType.Story, new UpsertCardTypeDto
        {
            Name = "User Story", ChecklistBlocksClose = true,
        });

        Assert.Equal("User Story", edited!.Name);
        Assert.Null(edited.NameKey);
        Assert.True(edited.ChecklistBlocksClose);
        Assert.Null(await Catalog().UpdateBuiltInAsync(Spike, new UpsertCardTypeDto { Name = "Not a built-in" }));
    }

    [Fact]
    public async Task A_hidden_type_is_hidden_in_the_project_and_below_it_and_shown_again_only_where_hidden()
    {
        Assert.True(await Catalog().SetHiddenAsync(ProjectId, (long)CardType.Task, true));

        var here = (await Catalog().GetForProjectAsync(ProjectId)).Single(t => t.Type == (long)CardType.Task);
        var below = (await Catalog().GetForProjectAsync(ChildProjectId)).Single(t => t.Type == (long)CardType.Task);
        Assert.True(here.IsHidden && here.HiddenHere);
        Assert.True(below.IsHidden);
        Assert.False(below.HiddenHere);

        await Catalog().SetHiddenAsync(ProjectId, (long)CardType.Task, false);
        Assert.False((await Catalog().GetForProjectAsync(ChildProjectId)).Single(t => t.Type == (long)CardType.Task).IsHidden);
    }

    [Fact]
    public async Task A_project_cannot_hide_a_type_it_cannot_see()
    {
        _db.Projects.Add(new Project { Id = 3, Name = "Unrelated", Key = "UNR", CreatedByName = "tester" });
        _db.SaveChanges();

        Assert.False(await Catalog().SetHiddenAsync(3, Initiative, true));
    }

    [Fact]
    public async Task An_unknown_scope_or_allowed_type_is_refused()
    {
        var scope = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Catalog().UpdateAsync(ProjectId, Initiative, new UpsertCardTypeDto { Name = "Initiative", Scope = "Everywhere" }));
        var allowed = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Catalog().UpdateAsync(ProjectId, Initiative, new UpsertCardTypeDto { Name = "Initiative", AllowedChildTypeIds = [999] }));

        Assert.Equal("cardTypes.unknownScope", scope.Error.Code);
        Assert.Equal("cardTypes.unknownAllowedType", allowed.Error.Code);
    }
}
