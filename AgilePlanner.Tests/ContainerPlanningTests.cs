using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// Planning a container moves the open work under it, at any depth, by the table in
/// Specs/CardHierarchy.md, "Planning a container": the backlog and sprints not started move, the
/// running sprint and closed work stay.
/// </summary>
public class ContainerPlanningTests : IDisposable
{
    private const long ProjectId = 1;
    private const long OtherProjectId = 2;
    private const long ReleaseType = 1000;
    private const long PlannedSprint = 10;
    private const long OtherPlannedSprint = 11;
    private const long RunningSprint = 12;
    private const long DoneSprint = 13;
    private const long ElsewhereSprint = 14;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());
    private int _number;

    public ContainerPlanningTests()
    {
        _db.Projects.AddRange(
            new Project { Id = ProjectId, Name = "Planner", Key = "AGP", CreatedByName = "tester" },
            new Project { Id = OtherProjectId, Name = "Other", Key = "OTH", CreatedByName = "tester" });
        // A plannable container on the Epic level, so it can hold a feature.
        _db.CardTypeDefinitions.Add(new CardTypeDefinition
        {
            Id = ReleaseType, ProjectId = ProjectId, Name = "Release", LevelId = BuiltInHierarchyLevels.EpicId, Plannable = true,
        });
        _db.Sprints.AddRange(
            Sprint(PlannedSprint, "Sprint 12", SprintStatus.Planned),
            Sprint(OtherPlannedSprint, "Sprint 13", SprintStatus.Planned),
            Sprint(RunningSprint, "Sprint 11", SprintStatus.Active),
            Sprint(DoneSprint, "Sprint 10", SprintStatus.Completed),
            Sprint(ElsewhereSprint, "Their sprint", SprintStatus.Planned, OtherProjectId));
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    private static Sprint Sprint(long id, string name, SprintStatus status, long projectId = ProjectId) => new()
    {
        Id = id, ProjectId = projectId, Name = name, Status = status, IsActive = status == SprintStatus.Active,
        CreatedByName = "tester",
    };

    private Card Add(long typeId, long? parentId = null, long? sprintId = null, bool closed = false, int? points = null)
    {
        var card = new Card
        {
            ProjectId = ProjectId, Number = ++_number, Title = $"Card {_number}", CardTypeId = typeId,
            ParentId = parentId, SprintId = sprintId, StoryPoints = points, CreatedByName = "tester",
            State = closed ? WorkflowState.ClosedName : WorkflowState.NewName,
            CompletedAt = closed ? DateTime.UtcNow : null,
        };
        _db.Cards.Add(card);
        _db.SaveChanges();
        return card;
    }

    private ContainerPlanning Planning()
    {
        var projects = new ProjectRepository(_db);
        var catalog = new CardTypeCatalog(new CardTypeDefinitionRepository(_db), new CardRepository(_db), new ProjectGraphCache(projects), TestMapper.Instance);
        return new ContainerPlanning(
            new CardRepository(_db), new SprintRepository(_db), projects, catalog, CardServiceHarness.Build(_db),
            new PlannerTransaction(_db), TestMapper.Instance, NullLogger<ContainerPlanning>.Instance);
    }

    private long? SprintOf(Card card)
    {
        _db.ChangeTracker.Clear();
        return _db.Cards.Single(c => c.Id == card.Id).SprintId;
    }

    // ---- the table ----

    [Theory]
    [InlineData(null, PlannedSprint, false, PlanOutcome.Moves)]                   // backlog -> sprint
    [InlineData(OtherPlannedSprint, PlannedSprint, false, PlanOutcome.Moves)]     // not started -> another
    [InlineData(RunningSprint, PlannedSprint, false, PlanOutcome.StaysInRunningSprint)]
    [InlineData(null, PlannedSprint, true, PlanOutcome.Closed)]
    [InlineData(PlannedSprint, PlannedSprint, false, PlanOutcome.AlreadyThere)]
    [InlineData(OtherPlannedSprint, null, false, PlanOutcome.Moves)]              // not started -> backlog
    [InlineData(RunningSprint, null, false, PlanOutcome.StaysInRunningSprint)]
    [InlineData(null, null, false, PlanOutcome.AlreadyThere)]
    public void What_happens_to_one_piece_of_work(long? from, long? to, bool closed, PlanOutcome expected)
    {
        var sprints = _db.Sprints.ToDictionary(s => s.Id);
        var work = new Card { SprintId = from, CompletedAt = closed ? DateTime.UtcNow : null };

        Assert.Equal(expected, ContainerPlanning.Outcome(work, to, sprints));
    }

    // ---- planning ----

    [Fact]
    public async Task Planning_moves_the_open_work_under_it_at_any_depth_and_leaves_the_rest()
    {
        var release = Add(ReleaseType);
        var feature = Add(BuiltInCardTypes.FeatureContainerId, release.Id);
        var inBacklog = Add((long)CardType.Story, release.Id, points: 3);
        var inFeature = Add((long)CardType.Story, feature.Id, points: 5);
        var inOtherSprint = Add((long)CardType.Story, feature.Id, OtherPlannedSprint);
        var running = Add((long)CardType.Story, release.Id, RunningSprint);
        var closed = Add((long)CardType.Story, release.Id, closed: true);

        var preview = await Planning().PreviewAsync(release.Id, PlannedSprint);
        Assert.Equal([inBacklog.Id, inFeature.Id, inOtherSprint.Id], preview!.Moving.Select(i => i.Id));
        Assert.Equal([running.Id], preview.InRunningSprint.Select(i => i.Id));
        Assert.Equal("Sprint 11", preview.InRunningSprint[0].SprintName);
        Assert.Equal(1, preview.Closed);
        Assert.Equal($"AGP-{inBacklog.Number}", preview.Moving[0].Ref);
        Assert.Null(SprintOf(inBacklog)); // a preview moves nothing

        await Planning().CommitAsync(release.Id, PlannedSprint);

        Assert.Equal(PlannedSprint, SprintOf(inBacklog));
        Assert.Equal(PlannedSprint, SprintOf(inFeature));
        Assert.Equal(PlannedSprint, SprintOf(inOtherSprint));
        Assert.Equal(RunningSprint, SprintOf(running));
        Assert.Null(SprintOf(closed));
        Assert.Null(SprintOf(release));
        Assert.Null(SprintOf(feature));
    }

    [Fact]
    public async Task Planning_back_to_the_backlog_takes_work_out_of_sprints_not_started()
    {
        var feature = Add(BuiltInCardTypes.FeatureContainerId);
        var planned = Add((long)CardType.Story, feature.Id, PlannedSprint);
        var running = Add((long)CardType.Story, feature.Id, RunningSprint);

        await Planning().CommitAsync(feature.Id, null);

        Assert.Null(SprintOf(planned));
        Assert.Equal(RunningSprint, SprintOf(running));
    }

    [Fact]
    public async Task A_container_whose_type_is_not_plannable_is_refused()
    {
        var epic = Add((long)CardType.Epic);

        var refused = await Assert.ThrowsAsync<ApiErrorException>(() => Planning().PreviewAsync(epic.Id, PlannedSprint));

        Assert.Equal("cards.notPlannable", refused.Error.Code);
        Assert.Equal("Epic", refused.Error.Args["type"]);
    }

    [Fact]
    public async Task A_sprint_of_another_project_or_one_that_is_complete_is_refused()
    {
        var feature = Add(BuiltInCardTypes.FeatureContainerId);

        var elsewhere = await Assert.ThrowsAsync<ApiErrorException>(() => Planning().CommitAsync(feature.Id, ElsewhereSprint));
        var done = await Assert.ThrowsAsync<ApiErrorException>(() => Planning().CommitAsync(feature.Id, DoneSprint));

        Assert.Equal("cards.planSprintElsewhere", elsewhere.Error.Code);
        Assert.Equal("cards.planSprintCompleted", done.Error.Code);
    }

    [Fact]
    public async Task A_container_that_is_not_there_plans_nothing()
    {
        Assert.Null(await Planning().PreviewAsync(999, PlannedSprint));
    }
}
