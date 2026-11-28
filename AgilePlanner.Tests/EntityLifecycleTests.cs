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
/// Telling plugins that something happened, whatever kind of thing it happened to.
/// </summary>
/// <remarks>
/// `IEntityLifecycleHook` is the general form of the card hooks (Specs/CodeQualityReview.md B1).
/// Observing cards alone rules out the most obvious integrations a planning tool has: notifying
/// somebody that a sprint closed, or that a test run failed.
///
/// The property that matters most here is not that hooks are called. It is that a badly behaved
/// one cannot damage the operation that triggered it. These run inline on the request thread, so a
/// plugin that throws is one `try` away from failing a sprint completion that has already written
/// to the database - and the plugin author is not the person who would see the bug report.
/// </remarks>
public class EntityLifecycleTests : IDisposable
{
    private const long ProjectId = 1;

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public void Dispose() => _db.Dispose();

    /// <summary>Records what it was told, so a test can assert on the context it received.</summary>
    private sealed class RecordingHook(string key = "recorder", params string[] kinds) : IEntityLifecycleHook
    {
        public string Key { get; } = key;
        public IReadOnlySet<string> Kinds { get; } = new HashSet<string>(kinds);
        public List<EntityLifecycleContext> Seen { get; } = [];

        public Task OnEntityEventAsync(EntityLifecycleContext context, CancellationToken ct)
        {
            Seen.Add(context);
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingHook(string key = "broken") : IEntityLifecycleHook
    {
        public string Key { get; } = key;
        public IReadOnlySet<string> Kinds { get; } = new HashSet<string>();

        public Task OnEntityEventAsync(EntityLifecycleContext context, CancellationToken ct) =>
            throw new InvalidOperationException("this plugin is broken");
    }

    private EntityLifecycle Dispatcher(params IEntityLifecycleHook[] hooks) =>
        new(hooks, new PluginGate(_db), TestNotices.Buffer(), NullLogger<EntityLifecycle>.Instance);

    private SprintService NewSprintService(params IEntityLifecycleHook[] hooks) => new(
        new SprintRepository(_db),
        new CardRepository(_db),
        new SprintScopeEventRepository(_db),
        CardServiceHarness.Changes(_db),
        new PlannerTransaction(_db),
        Dispatcher(hooks),
        TestNotices.Buffer(),
        new ChangeOrigin(_db),
        TestMapper.Instance,
        NullLogger<SprintService>.Instance);

    private Sprint AddSprint()
    {
        var sprint = new Sprint
        {
            ProjectId = ProjectId,
            Name = "Sprint 1",
            IsActive = true,
            CreatedByName = "alice",
        };
        _db.Set<Sprint>().Add(sprint);
        _db.SaveChanges();
        return sprint;
    }

    // ---- the dispatcher ------------------------------------------------------------------------

    [Fact]
    public async Task A_hook_receives_the_event_it_was_raised_with()
    {
        var hook = new RecordingHook();

        await Dispatcher(hook).RaiseAsync(
            EntityKinds.Sprint, 7, ProjectId, EntityLifecycleEvent.Transitioned,
            actorName: "alice", transition: "completed",
            ct: TestContext.Current.CancellationToken);

        var seen = Assert.Single(hook.Seen);
        Assert.Equal(EntityKinds.Sprint, seen.EntityKind);
        Assert.Equal(7, seen.EntityId);
        Assert.Equal(ProjectId, seen.ProjectId);
        Assert.Equal(EntityLifecycleEvent.Transitioned, seen.Event);
        Assert.Equal("completed", seen.Transition);
        Assert.Equal("alice", seen.ActorName);
    }

    /// <summary>
    /// An empty kind set means everything. Filtering there keeps an uninterested plugin off the
    /// request path entirely, which matters because these run inline.
    /// </summary>
    [Fact]
    public async Task A_hook_that_names_no_kinds_hears_everything()
    {
        var hook = new RecordingHook();
        var dispatcher = Dispatcher(hook);

        await dispatcher.RaiseAsync(EntityKinds.Sprint, 1, ProjectId, EntityLifecycleEvent.Created, "a", ct: TestContext.Current.CancellationToken);
        await dispatcher.RaiseAsync(EntityKinds.Project, 2, ProjectId, EntityLifecycleEvent.Updated, "a", ct: TestContext.Current.CancellationToken);

        Assert.Equal(2, hook.Seen.Count);
    }

    [Fact]
    public async Task A_hook_that_names_kinds_hears_only_those()
    {
        var hook = new RecordingHook("recorder", EntityKinds.Sprint);
        var dispatcher = Dispatcher(hook);

        await dispatcher.RaiseAsync(EntityKinds.Sprint, 1, ProjectId, EntityLifecycleEvent.Created, "a", ct: TestContext.Current.CancellationToken);
        await dispatcher.RaiseAsync(EntityKinds.TestRun, 2, ProjectId, EntityLifecycleEvent.Created, "a", ct: TestContext.Current.CancellationToken);

        Assert.Equal(EntityKinds.Sprint, Assert.Single(hook.Seen).EntityKind);
    }

    /// <summary>
    /// The rule this class exists for. The sprint DID complete; a plugin that could not be told is
    /// not a reason to fail the request.
    /// </summary>
    [Fact]
    public async Task A_throwing_hook_does_not_escape_the_dispatcher()
    {
        await Dispatcher(new ThrowingHook()).RaiseAsync(
            EntityKinds.Sprint, 1, ProjectId, EntityLifecycleEvent.Created, "a", ct: TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// And it does not take the other plugins with it. One broken plugin must not silence every
    /// integration on the instance.
    /// </summary>
    [Fact]
    public async Task A_throwing_hook_does_not_stop_the_next_one()
    {
        var good = new RecordingHook();

        await Dispatcher(new ThrowingHook(), good).RaiseAsync(
            EntityKinds.Sprint, 1, ProjectId, EntityLifecycleEvent.Created, "a", ct: TestContext.Current.CancellationToken);

        Assert.Single(good.Seen);
    }

    [Fact]
    public async Task Raising_with_no_hooks_registered_does_nothing_and_does_not_throw()
    {
        await Dispatcher().RaiseAsync(EntityKinds.Sprint, 1, ProjectId, EntityLifecycleEvent.Created, "a", ct: TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Events carry whatever the raising service chose to include, as strings. A hook needing more
    /// reads it back through the SDK's data interfaces, where the capability checks apply.
    /// </summary>
    [Fact]
    public async Task Details_reach_the_hook()
    {
        var hook = new RecordingHook();

        await Dispatcher(hook).RaiseAsync(
            EntityKinds.Sprint, 1, ProjectId, EntityLifecycleEvent.Transitioned, "a",
            transition: "completed",
            details: new Dictionary<string, string?> { ["name"] = "Sprint 1", ["committedPoints"] = "13" },
            ct: TestContext.Current.CancellationToken);

        var seen = Assert.Single(hook.Seen);
        Assert.Equal("Sprint 1", seen.Details["name"]);
        Assert.Equal("13", seen.Details["committedPoints"]);
    }

    // ---- raised for real -----------------------------------------------------------------------

    [Fact]
    public async Task Completing_a_sprint_tells_the_hooks()
    {
        var hook = new RecordingHook();
        var sprint = AddSprint();

        await NewSprintService(hook).CompleteAsync(sprint.Id);

        var seen = Assert.Single(hook.Seen);
        Assert.Equal(EntityKinds.Sprint, seen.EntityKind);
        Assert.Equal(sprint.Id, seen.EntityId);
        Assert.Equal("completed", seen.Transition);
        Assert.Equal("Sprint 1", seen.Details["name"]);
    }

    /// <summary>
    /// Alice created the sprint and Bob completed it. The event is about the completion.
    /// </summary>
    [Fact]
    public async Task A_sprint_event_names_whoever_acted_not_whoever_created_the_sprint()
    {
        var hook = new RecordingHook();
        var sprint = AddSprint();
        _db.AuditActor = AuditActor.User("bob");

        await NewSprintService(hook).CompleteAsync(sprint.Id);

        Assert.Equal("bob", Assert.Single(hook.Seen).ActorName);
    }

    [Fact]
    public async Task Activating_a_sprint_tells_the_hooks()
    {
        var hook = new RecordingHook();
        var sprint = AddSprint();

        await NewSprintService(hook).ActivateAsync(sprint.Id);

        Assert.Equal("activated", Assert.Single(hook.Seen).Transition);
    }

    /// <summary>
    /// The end-to-end version of the isolation rule: a plugin that throws while being told about a
    /// completion must not undo the completion.
    /// </summary>
    [Fact]
    public async Task A_broken_plugin_cannot_fail_a_sprint_completion()
    {
        var sprint = AddSprint();

        var result = await NewSprintService(new ThrowingHook()).CompleteAsync(sprint.Id);

        Assert.NotNull(result);
        Assert.Equal(SprintStatus.Completed, _db.Set<Sprint>().Single().Status);
        Assert.NotNull(_db.Set<Sprint>().Single().CompletedAt);
    }

    // ---- cards ---------------------------------------------------------------------------------

    private static CreateCardDto NewCard() =>
        new() { ProjectId = ProjectId, Title = "A card", Type = (int)CardType.Task };

    /// <summary>
    /// Cards have a hook of their own, and are raised here as well, so that a plugin observing
    /// everything through this one hook does not have to implement a second for cards.
    /// </summary>
    [Fact]
    public async Task Creating_changing_and_removing_a_card_tells_the_hooks()
    {
        var hook = new RecordingHook();
        var cards = CardServiceHarness.Build(_db, entityHooks: [hook]);

        var card = await cards.AddAsync(NewCard(), "tester");
        await cards.SetStateAsync(card.Id, WorkflowState.ClosedName);
        await cards.DeleteAsync(card.Id);

        Assert.Equal(
            [EntityLifecycleEvent.Created, EntityLifecycleEvent.Updated, EntityLifecycleEvent.Deleted],
            hook.Seen.Select(seen => seen.Event));
        Assert.All(hook.Seen, seen =>
            Assert.Equal((EntityKinds.Card, card.Id, ProjectId), (seen.EntityKind, seen.EntityId, seen.ProjectId)));
    }

    [Fact]
    public async Task A_card_event_says_which_card_what_state_and_what_state_it_left()
    {
        var hook = new RecordingHook();
        var cards = CardServiceHarness.Build(_db, entityHooks: [hook]);
        var card = await cards.AddAsync(NewCard(), "tester");

        await cards.SetStateAsync(card.Id, WorkflowState.ClosedName);
        await cards.SetFlagsAsync(card.Id, new FlagCardDto { IsFlagged = true });

        var created = hook.Seen[0].Details;
        Assert.Equal((card.Number.ToString(), "A card", WorkflowState.NewName), (created["number"], created["title"], created["state"]));
        Assert.False(created.ContainsKey("previousState"));
        var closed = hook.Seen[1].Details;
        Assert.Equal((WorkflowState.ClosedName, WorkflowState.NewName), (closed["state"], closed["previousState"]));
        // A change that left the state alone does not claim to have moved it.
        Assert.False(hook.Seen[2].Details.ContainsKey("previousState"));
    }

    [Fact]
    public async Task A_card_event_names_whoever_made_the_change()
    {
        var hook = new RecordingHook();
        _db.AuditActor = AuditActor.User("alice");

        await CardServiceHarness.Build(_db, entityHooks: [hook]).AddAsync(NewCard(), "tester");

        Assert.Equal("alice", Assert.Single(hook.Seen).ActorName);
    }

    [Fact]
    public async Task A_broken_plugin_cannot_fail_a_card_write()
    {
        var card = await CardServiceHarness.Build(_db, entityHooks: [new ThrowingHook()]).AddAsync(NewCard(), "tester");

        Assert.Equal("A card", _db.Cards.Single(c => c.Id == card.Id).Title);
    }
}
