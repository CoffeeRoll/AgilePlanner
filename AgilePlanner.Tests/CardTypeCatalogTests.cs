using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// What a card type does follows from the level it sits on and its settings, never from which type
/// it is (Specs/CardHierarchy.md). These pin the seed the built-ins start from, what is derived from
/// a level, and that a stored row, not the code copy, is what the catalog answers with.
/// </summary>
public class CardTypeCatalogTests : IDisposable
{
    private const long ProjectId = 1;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public CardTypeCatalogTests()
    {
        _db.Projects.Add(new Project { Id = ProjectId, Name = "Planner", Key = "AGP", CreatedByName = "tester" });
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    private CardTypeCatalog Catalog() => new(
        new CardTypeDefinitionRepository(_db),
        new CardRepository(_db),
        new ProjectGraphCache(new ProjectRepository(_db)),
        TestMapper.Instance);

    // ---- the seed ----

    [Theory]
    [InlineData(CardType.Task)]
    [InlineData(CardType.Bug)]
    [InlineData(CardType.Story)]
    public void Work_types_sit_on_the_work_level_and_are_schedulable(CardType type)
    {
        var info = BuiltInCardTypes.For(type);
        Assert.Equal(HierarchyLevel.WorkId, info.LevelId);
        Assert.Equal(CardTypeKind.WorkItem, info.Kind);
        Assert.True(info.Schedulable);
        Assert.False(info.CanContainChildren);
    }

    [Fact]
    public void The_seeded_ladder_runs_work_feature_epic_program_epic()
    {
        var ranks = new[]
        {
            BuiltInCardTypes.For((long)CardType.Task)!.Level,
            BuiltInCardTypes.For(BuiltInCardTypes.FeatureContainerId)!.Level,
            BuiltInCardTypes.For((long)CardType.Epic)!.Level,
            BuiltInCardTypes.For((long)CardType.ProgramEpic)!.Level,
        };

        Assert.Equal([0, 1, 2, 3], ranks);
    }

    [Fact]
    public void Containers_are_not_schedulable_but_hold_cards_and_roll_up()
    {
        foreach (var id in new[] { BuiltInCardTypes.FeatureContainerId, (long)CardType.Epic, (long)CardType.ProgramEpic })
        {
            var info = BuiltInCardTypes.For(id)!;
            Assert.Equal(CardTypeKind.Container, info.Kind);
            Assert.False(info.Schedulable);
            Assert.True(info.CanContainChildren);
            Assert.True(info.RollUpCompletion);
        }
    }

    [Fact]
    public void The_feature_container_is_plannable_and_no_other_seeded_type_is()
    {
        Assert.Equal([BuiltInCardTypes.FeatureContainerId], BuiltInCardTypes.All.Where(t => t.Plannable).Select(t => t.Id));
    }

    [Fact]
    public void A_milestone_is_a_marker_on_no_level()
    {
        var info = BuiltInCardTypes.For(CardType.Milestone);
        Assert.Equal(CardTypeKind.Marker, info.Kind);
        Assert.Null(info.LevelId);
        Assert.Null(info.Level);
        Assert.False(info.Schedulable);
        Assert.False(info.CanContainChildren);
        Assert.Equal(CardTypeScope.Both, info.Scope);
    }

    /// <summary>
    /// The program rules, as settings on the program epic rather than code naming it.
    /// </summary>
    [Fact]
    public void A_program_epic_lives_in_programs_holds_epics_and_program_epics_and_bounds_their_dates()
    {
        var info = BuiltInCardTypes.For(CardType.ProgramEpic);
        Assert.Equal(CardTypeScope.Program, info.Scope);
        Assert.True(info.ChildrenWithinDates);
        Assert.Equal([(long)CardType.Epic, (long)CardType.ProgramEpic], info.AllowedChildTypeIds.Order());
    }

    [Fact]
    public void The_work_item_feature_and_the_subtask_are_retired()
    {
        Assert.True(BuiltInCardTypes.For(CardType.Feature).IsRetired);
        Assert.True(BuiltInCardTypes.For(CardType.Subtask).IsRetired);
        Assert.Equal(2, BuiltInCardTypes.All.Count(t => t.IsRetired));
    }

    [Fact]
    public void The_original_eight_keep_ids_equal_to_their_enum_values()
    {
        Assert.All(BuiltInCardTypes.All.Where(t => t.Type is not null), t => Assert.Equal((long)t.Type!.Value, t.Id));
        Assert.Null(BuiltInCardTypes.For(BuiltInCardTypes.FeatureContainerId)!.Type);
        Assert.False(BuiltInCardTypes.IsBuiltInId(1000)); // a custom id
        Assert.All(BuiltInCardTypes.All, t => Assert.True(t.IsBuiltIn));
    }

    // ---- what the catalog answers with ----

    /// <summary>
    /// A system admin may change a built-in's row; the code copy is only the seed.
    /// </summary>
    [Fact]
    public async Task A_stored_built_in_row_overrides_the_seed()
    {
        _db.CardTypeDefinitions.Add(new CardTypeDefinition
        {
            Id = (long)CardType.Story, Name = "User Story", Color = "#2E7D32", IsBuiltIn = true,
            LevelId = HierarchyLevel.WorkId, ChecklistBlocksClose = true,
        });
        _db.SaveChanges();

        var story = await Catalog().ResolveAsync((long)CardType.Story);

        Assert.Equal("User Story", story.Name);
        Assert.True(story.ChecklistBlocksClose);
    }

    [Fact]
    public async Task A_type_on_a_stored_level_takes_its_rank_and_name_from_it()
    {
        _db.HierarchyLevels.AddRange(BuiltInHierarchyLevels.All.Select(l => new HierarchyLevel
        {
            Id = l.Id, Name = l.Id == BuiltInHierarchyLevels.EpicId ? "Initiative" : l.Name, Rank = l.Rank,
        }));
        _db.SaveChanges();

        var epic = await Catalog().ResolveAsync((long)CardType.Epic);

        Assert.Equal("Initiative", epic.LevelName);
        Assert.Equal(2, epic.Level);
    }

    [Theory]
    [InlineData("WorkItem", CardTypeKind.WorkItem, 0)]
    [InlineData("Container", CardTypeKind.Container, 1)]
    [InlineData("Marker", CardTypeKind.Marker, null)]
    public async Task A_new_custom_type_sits_on_the_level_its_kind_implies(string kind, CardTypeKind expected, int? rank)
    {
        var created = await Catalog().CreateAsync(ProjectId, new UpsertCardTypeDto { Name = "Spike", Kind = kind });

        Assert.Equal(expected.ToString(), created.Kind);
        Assert.Equal(rank, created.Level);
        Assert.False(created.IsBuiltIn);
    }

    [Fact]
    public async Task A_new_custom_type_can_be_put_on_a_level_by_id()
    {
        var created = await Catalog().CreateAsync(
            ProjectId, new UpsertCardTypeDto { Name = "Initiative", LevelId = BuiltInHierarchyLevels.ProgramEpicId });

        Assert.Equal("Container", created.Kind);
        Assert.Equal(3, created.Level);
        Assert.True(created.CanContainChildren);
    }

    [Fact]
    public async Task A_level_that_does_not_exist_is_refused()
    {
        var refused = await Assert.ThrowsAsync<ApiErrorException>(
            () => Catalog().CreateAsync(ProjectId, new UpsertCardTypeDto { Name = "Nowhere", LevelId = 99 }));

        Assert.Equal("cardTypes.unknownLevel", refused.Error.Code);
    }

    [Fact]
    public async Task A_project_lists_the_built_ins_in_seed_order_then_its_own_types()
    {
        _db.CardTypeDefinitions.Add(new CardTypeDefinition
        {
            Id = 1000, ProjectId = ProjectId, Name = "Spike", LevelId = HierarchyLevel.WorkId,
        });
        _db.SaveChanges();

        var types = await Catalog().GetForProjectAsync(ProjectId);

        Assert.Equal(
            BuiltInCardTypes.All.OrderBy(t => t.SortOrder).Select(t => t.Name).Append("Spike"),
            types.Select(t => t.Name));
    }

    [Fact]
    public async Task The_levels_come_lowest_first()
    {
        var levels = await Catalog().GetLevelsAsync();

        Assert.Equal([0, 1, 2, 3], levels.Select(l => l.Rank));
        Assert.Equal(HierarchyLevel.WorkId, levels[0].Id);
    }
}
