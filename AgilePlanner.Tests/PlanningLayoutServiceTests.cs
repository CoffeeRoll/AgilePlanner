using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// A planning layout is one to three columns, none repeated, a level column on a level above work
/// (Specs/PlanningLayouts.md, "Layouts on the planning page").
/// </summary>
public class PlanningLayoutServiceTests : IDisposable
{
    private const long ProjectId = 1;
    private const long OtherProjectId = 2;
    private static readonly Guid Me = Guid.NewGuid();
    private static readonly Guid Someone = Guid.NewGuid();

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    private PlanningLayoutService Service()
    {
        var catalog = new CardTypeCatalog(
            new CardTypeDefinitionRepository(_db), new CardRepository(_db),
            new ProjectGraphCache(new ProjectRepository(_db)), TestMapper.Instance);
        return new PlanningLayoutService(new PlanningLayoutRepository(_db), catalog, TestMapper.Instance,
            NullLogger<PlanningLayoutService>.Instance);
    }

    private static PlanningLayoutColumnDto Backlog => new() { Kind = PlanningColumnKinds.Backlog };
    private static PlanningLayoutColumnDto Sprints => new() { Kind = PlanningColumnKinds.Sprints };
    private static PlanningLayoutColumnDto Level(long id) => new() { Kind = PlanningColumnKinds.Level, LevelId = id };

    private static SavePlanningLayoutDto Layout(string name, params PlanningLayoutColumnDto[] columns) =>
        new() { Name = name, Columns = [.. columns] };

    [Fact]
    public async Task A_layout_keeps_its_columns_in_order()
    {
        var saved = await Service().CreateAsync(Me, ProjectId,
            Layout(" Breakdown ", Level(BuiltInHierarchyLevels.EpicId), Level(BuiltInHierarchyLevels.FeatureId), Backlog));

        Assert.Equal("Breakdown", saved.Name);
        Assert.True(saved.IsMine);
        Assert.Null(saved.ProjectId);
        Assert.Equal(
            [(PlanningColumnKinds.Level, (long?)BuiltInHierarchyLevels.EpicId), (PlanningColumnKinds.Level, BuiltInHierarchyLevels.FeatureId), (PlanningColumnKinds.Backlog, null)],
            saved.Columns.Select(c => (c.Kind, c.LevelId)));
    }

    public static TheoryData<string, PlanningLayoutColumnDto[]> Refused => new()
    {
        { "planningLayouts.columnCount", [] },
        { "planningLayouts.columnCount", [Backlog, Sprints, Level(BuiltInHierarchyLevels.EpicId), Level(BuiltInHierarchyLevels.FeatureId)] },
        { "planningLayouts.unknownColumn", [new() { Kind = "burndown" }] },
        { "planningLayouts.duplicateColumn", [Backlog, Backlog] },
        { "planningLayouts.duplicateColumn", [Level(BuiltInHierarchyLevels.EpicId), Level(BuiltInHierarchyLevels.EpicId)] },
        { "planningLayouts.levelNotFound", [Level(HierarchyLevel.WorkId)] },
        { "planningLayouts.levelNotFound", [Level(999)] },
        { "planningLayouts.levelNotFound", [new() { Kind = PlanningColumnKinds.Level }] },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public async Task A_layout_that_breaks_a_rule_is_refused(string code, PlanningLayoutColumnDto[] columns)
    {
        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => Service().CreateAsync(Me, ProjectId, Layout("Mine", columns)));

        Assert.Equal(code, refused.Error.Code);
    }

    [Fact]
    public async Task A_layout_needs_a_name()
    {
        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => Service().CreateAsync(Me, ProjectId, Layout("  ", Backlog)));

        Assert.Equal("planningLayouts.nameRequired", refused.Error.Code);
    }

    /// <summary>
    /// A personal layout is seen in every project, by its owner alone; a shared one by everyone in
    /// its project.
    /// </summary>
    [Fact]
    public async Task Each_user_sees_their_own_layouts_and_the_project_s_shared_ones()
    {
        await Service().CreateAsync(Me, OtherProjectId, Layout("Mine", Backlog));
        await Service().CreateAsync(Someone, ProjectId, Layout("Theirs", Backlog));
        await Service().CreateAsync(Someone, ProjectId, new SavePlanningLayoutDto { Name = "Team", Columns = [Backlog, Sprints], Shared = true });
        await Service().CreateAsync(Someone, OtherProjectId, new SavePlanningLayoutDto { Name = "Elsewhere", Columns = [Backlog], Shared = true });

        var seen = await Service().ListAsync(Me, ProjectId);

        Assert.Equal([("Mine", true), ("Team", false)], seen.Select(l => (l.Name, l.IsMine)));
    }

    [Fact]
    public async Task A_change_replaces_the_columns_and_leaves_what_it_does_not_name()
    {
        var created = await Service().CreateAsync(Me, ProjectId, Layout("Planning", Backlog, Sprints));
        var layout = await Service().FindAsync(created.Id);

        var changed = await Service().UpdateAsync(Me, layout!, new SavePlanningLayoutDto { Columns = [Sprints, Level(BuiltInHierarchyLevels.FeatureId)] });

        Assert.Equal("Planning", changed.Name);
        Assert.Equal([PlanningColumnKinds.Sprints, PlanningColumnKinds.Level], changed.Columns.Select(c => c.Kind));
        _db.ChangeTracker.Clear();
        Assert.Equal(2, _db.PlanningLayoutColumns.Count(c => c.LayoutId == created.Id));
    }

    [Fact]
    public async Task There_is_room_for_so_many_personal_layouts()
    {
        for (var i = 0; i < PlanningLayout.MaxLayouts; i++)
        {
            await Service().CreateAsync(Me, ProjectId, Layout($"Layout {i}", Backlog));
        }

        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => Service().CreateAsync(Me, ProjectId, Layout("One more", Backlog)));

        Assert.Equal("planningLayouts.tooMany", refused.Error.Code);
    }

    [Fact]
    public async Task A_shared_layout_stays_its_owner_s()
    {
        var created = await Service().CreateAsync(Me, ProjectId, Layout("Refinement", Backlog));
        var layout = await Service().FindAsync(created.Id);

        var shared = await Service().ShareAsync(Someone, layout!, ProjectId);

        Assert.Equal(ProjectId, shared.ProjectId);
        Assert.False(shared.IsMine);
        _db.ChangeTracker.Clear();
        Assert.Equal(Me, _db.PlanningLayouts.Single().OwnerUserId);
    }
}
