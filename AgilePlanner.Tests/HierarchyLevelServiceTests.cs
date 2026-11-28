using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// Levels are added anywhere above work and renamed, never reordered, and work stays at rank 0
/// (Specs/CardHierarchy.md, "Levels").
/// </summary>
public class HierarchyLevelServiceTests : IDisposable
{
    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public HierarchyLevelServiceTests()
    {
        _db.HierarchyLevels.AddRange(BuiltInHierarchyLevels.All.Select(l => new HierarchyLevel
        {
            Id = l.Id, Name = l.Name, NameKey = l.NameKey, PluralName = l.PluralName, PluralNameKey = l.PluralNameKey, Rank = l.Rank,
        }));
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    private HierarchyLevelService Service() => new(
        new CardTypeDefinitionRepository(_db), new PlannerTransaction(_db), TestMapper.Instance,
        NullLogger<HierarchyLevelService>.Instance);

    private List<string> Ladder() => _db.HierarchyLevels.OrderBy(l => l.Rank).Select(l => l.Name).ToList();

    [Fact]
    public async Task A_level_added_without_a_rank_goes_on_top()
    {
        var added = await Service().AddAsync(new UpsertHierarchyLevelDto { Name = "Portfolio" });

        Assert.Equal(4, added.Rank);
        Assert.Equal(["Work", "Feature", "Epic", "Program Epic", "Portfolio"], Ladder());
    }

    /// <summary>
    /// The levels above move up one to make room, so every existing parent stays above its children.
    /// </summary>
    [Fact]
    public async Task A_level_added_between_two_keeps_the_order_of_the_rest()
    {
        await Service().AddAsync(new UpsertHierarchyLevelDto { Name = "Initiative", Rank = 2 });

        Assert.Equal(["Work", "Feature", "Initiative", "Epic", "Program Epic"], Ladder());
        Assert.Equal(3, _db.HierarchyLevels.Single(l => l.Id == BuiltInHierarchyLevels.EpicId).Rank);
    }

    [Fact]
    public async Task Nothing_goes_below_or_beside_work()
    {
        var refused = await Assert.ThrowsAsync<ApiErrorException>(
            () => Service().AddAsync(new UpsertHierarchyLevelDto { Name = "Chores", Rank = 0 }));

        Assert.Equal("cardTypes.workLevelFixed", refused.Error.Code);
    }

    [Fact]
    public async Task Renaming_a_seeded_level_stops_showing_its_translation()
    {
        var renamed = await Service().RenameAsync(BuiltInHierarchyLevels.EpicId, new UpsertHierarchyLevelDto { Name = "Theme" });

        Assert.Equal("Theme", renamed!.Name);
        Assert.Null(renamed.NameKey);
        Assert.Equal(2, renamed.Rank);
    }

    [Fact]
    public async Task A_level_added_without_a_plural_is_called_by_its_name()
    {
        var plain = await Service().AddAsync(new UpsertHierarchyLevelDto { Name = "Portfolio" });
        var named = await Service().AddAsync(new UpsertHierarchyLevelDto { Name = "Theme", PluralName = " Themes " });

        Assert.Equal("Portfolio", plain.PluralName);
        Assert.Equal("Themes", named.PluralName);
        Assert.Null(named.PluralNameKey);
    }

    /// <summary>
    /// A level renamed without a plural would otherwise be headed by its old one ("Epics" over a
    /// level now called "Theme").
    /// </summary>
    [Fact]
    public async Task Renaming_a_level_without_a_plural_drops_the_old_plural()
    {
        var renamed = await Service().RenameAsync(BuiltInHierarchyLevels.EpicId, new UpsertHierarchyLevelDto { Name = "Theme" });

        Assert.Equal("Theme", renamed!.PluralName);
        Assert.Null(renamed.PluralNameKey);
    }

    [Fact]
    public async Task Renaming_only_the_plural_keeps_the_seeded_name()
    {
        var renamed = await Service().RenameAsync(
            BuiltInHierarchyLevels.EpicId, new UpsertHierarchyLevelDto { Name = "Epic", PluralName = "Epics of note" });

        Assert.Equal(("Epic", "cards.levels.epic"), (renamed!.Name, renamed.NameKey));
        Assert.Equal(("Epics of note", (string?)null), (renamed.PluralName, renamed.PluralNameKey));
    }

    [Fact]
    public async Task Saving_the_same_name_and_plural_changes_nothing()
    {
        var same = await Service().RenameAsync(BuiltInHierarchyLevels.EpicId, new UpsertHierarchyLevelDto { Name = "Epic" });

        Assert.Equal(("Epics", "cards.levelPlurals.epic"), (same!.PluralName, same.PluralNameKey));
    }

    [Fact]
    public async Task A_level_needs_a_name()
    {
        var refused = await Assert.ThrowsAsync<ApiErrorException>(
            () => Service().RenameAsync(BuiltInHierarchyLevels.EpicId, new UpsertHierarchyLevelDto { Name = "  " }));

        Assert.Equal("cardTypes.levelNameRequired", refused.Error.Code);
    }

    [Fact]
    public async Task The_work_level_and_a_level_in_use_cannot_be_deleted_and_an_empty_one_can()
    {
        _db.CardTypeDefinitions.Add(new CardTypeDefinition { Id = 1000, ProjectId = 1, Name = "Initiative", LevelId = BuiltInHierarchyLevels.EpicId });
        _db.SaveChanges();

        var work = await Assert.ThrowsAsync<ApiErrorException>(() => Service().DeleteAsync(HierarchyLevel.WorkId));
        var used = await Assert.ThrowsAsync<ApiErrorException>(() => Service().DeleteAsync(BuiltInHierarchyLevels.EpicId));

        Assert.Equal("cardTypes.workLevelFixed", work.Error.Code);
        Assert.Equal("cardTypes.levelInUse", used.Error.Code);
        Assert.True(await Service().DeleteAsync(BuiltInHierarchyLevels.FeatureId));
        Assert.DoesNotContain("Feature", Ladder());
    }
}
