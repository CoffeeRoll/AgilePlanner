using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Services;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgilePlanner.Tests;

/// <summary>
/// Where notices come from. A change that raises none leaves every open board quietly wrong,
/// which nobody notices until two people disagree about what is on it.
/// </summary>
public class LiveNoticeSourceTests : IDisposable
{
    private const long ProjectId = 1;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public LiveNoticeSourceTests()
    {
        _db.Projects.Add(new Project { Id = ProjectId, Name = "Project", Key = "PR", Type = ProjectType.Scrum, CreatedByName = "tester" });
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(EntityLifecycleEvent.Created, "created")]
    [InlineData(EntityLifecycleEvent.Updated, "updated")]
    [InlineData(EntityLifecycleEvent.Deleted, "deleted")]
    public async Task A_card_change_tells_the_pages_open_on_its_project(EntityLifecycleEvent change, string action)
    {
        var (notices, listener) = await TestNotices.ListenAsync(ProjectId);

        await Lifecycle(notices).RaiseAsync(EntityKinds.Card, 42, ProjectId, change, "alice", ct: Cancel);

        Assert.Equal([$"card:42:{action}"], await listener.HeardAsync());
    }

    [Fact]
    public async Task A_sprint_transition_is_named_by_the_transition()
    {
        var (notices, listener) = await TestNotices.ListenAsync(ProjectId);

        await Lifecycle(notices).RaiseAsync(
            EntityKinds.Sprint, 7, ProjectId, EntityLifecycleEvent.Transitioned, "alice", transition: "completed", ct: Cancel);

        Assert.Equal(["sprint:7:completed"], await listener.HeardAsync());
    }

    [Fact]
    public async Task Kinds_no_page_shows_live_raise_nothing()
    {
        var (notices, listener) = await TestNotices.ListenAsync(ProjectId);

        await Lifecycle(notices).RaiseAsync(EntityKinds.Comment, 3, ProjectId, EntityLifecycleEvent.Created, "alice", ct: Cancel);

        Assert.Empty(await listener.HeardAsync());
    }

    [Fact]
    public async Task Creating_editing_and_deleting_a_sprint_each_tell_the_pages()
    {
        var (notices, listener) = await TestNotices.ListenAsync(ProjectId);
        var sprints = Sprints(notices);

        var sprint = await sprints.AddAsync(new CreateSprintDto { ProjectId = ProjectId, Name = "Sprint 1" }, "alice");
        await sprints.UpdateAsync(sprint.Id, new UpdateSprintDto { Name = "Sprint one" });
        await sprints.DeleteAsync(sprint.Id);

        Assert.Equal([$"sprint:{sprint.Id}:created", $"sprint:{sprint.Id}:updated", $"sprint:{sprint.Id}:deleted"],
            await listener.HeardAsync());
    }

    [Fact]
    public async Task Deleting_a_sprint_that_is_not_there_tells_nobody()
    {
        var (notices, listener) = await TestNotices.ListenAsync(ProjectId);

        Assert.False(await Sprints(notices).DeleteAsync(999));

        Assert.Empty(await listener.HeardAsync());
    }

    [Fact]
    public async Task Starting_a_sprint_tells_the_pages_once()
    {
        var (notices, listener) = await TestNotices.ListenAsync(ProjectId);
        var sprints = Sprints(notices);
        var sprint = await sprints.AddAsync(new CreateSprintDto { ProjectId = ProjectId, Name = "Sprint 1" }, "alice");
        await listener.HeardAsync();

        await sprints.ActivateAsync(sprint.Id);

        Assert.Equal([$"sprint:{sprint.Id}:activated"], await listener.HeardAsync());
    }

    private EntityLifecycle Lifecycle(ApiService.LiveNotices.LiveNoticeBuffer notices) =>
        new([], new PluginGate(_db), notices, NullLogger<EntityLifecycle>.Instance);

    private SprintService Sprints(ApiService.LiveNotices.LiveNoticeBuffer notices) => new(
        new SprintRepository(_db),
        new CardRepository(_db),
        new SprintScopeEventRepository(_db),
        CardServiceHarness.Changes(_db),
        new PlannerTransaction(_db),
        Lifecycle(notices),
        notices,
        new ChangeOrigin(_db),
        TestMapper.Instance,
        NullLogger<SprintService>.Instance);
}
