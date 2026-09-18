using AgilePlanner.ApiService.Resources;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging.Abstractions;
using System.Security.Claims;

namespace AgilePlanner.Tests;

/// <summary>
/// The broadened plugin data surface (Specs/PluginDataAccess.md section D-section G). The enforcement RULE is
/// pinned by <see cref="PluginAuthorizerTests"/>; what these pin is that every operation on the
/// surface actually applies it, against the right project, with the right capability - and that the
/// rails hold.
/// </summary>
public class PluginDataSurfaceTests : IDisposable
{
    private const long Home = 1, Foreign = 2;

    private readonly ApplicationDbContext _db;
    private readonly FakeCardService _cards = new();
    private readonly FakeSprintService _sprints = new();
    private readonly FakeCommentService _comments;
    private readonly FakeResourceGraph _graph = new();
    private readonly FakeResourceRepository _resources = new();

    public PluginDataSurfaceTests()
    {
        _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());
        _comments = new FakeCommentService(_cards);
    }

    public void Dispose() => _db.Dispose();

    private static readonly ClaimsPrincipal Alice =
        new(new ClaimsIdentity([new Claim(ClaimTypes.Name, "alice")], "test"));

    /// <summary>
    /// How a Keycloak bearer token actually arrives: no name claim, only
    /// <c>preferred_username</c>. Reading Identity.Name alone reports this person as unidentified.
    /// </summary>
    private static readonly ClaimsPrincipal BearerBob =
        new(new ClaimsIdentity([new Claim("preferred_username", "bob")], "test"));

    /// <summary>
    /// A plugin that may do everything, in a project the user can edit - so a test that
    /// wants to prove one specific check has to remove exactly one thing.
    /// </summary>
    private IPluginData Data(
        IEnumerable<string>? capabilities = null,
        long[]? enabledIn = null,
        long[]? systemActorIn = null,
        FakeMemberService? members = null)
    {
        var whoCanWhat = members ?? new FakeMemberService { CanRead = [Home], CanWrite = [Home] };
        var deps = new PluginDataDependencies(
            _cards,
            _comments,
            _sprints,
            whoCanWhat,
            new OwningProjectResolver(_cards, _comments, _sprints, _resources),
            new PluginAuthorizer(
                whoCanWhat,
                new FakePluginEnablement(enabledIn ?? [Home, Foreign]),
                new FakeGrantStore(capabilities ?? AllCapabilities, systemActorIn ?? []),
                NullLogger<PluginAuthorizer>.Instance),
            _graph,
            _db,
            NullLogger<PluginDataService>.Instance);

        return new PluginDataFactory(deps).For(new PluginIdentity("Test plugin", "AgilePlanner.Plugins.Test"));
    }

    private static readonly string[] AllCapabilities =
    [
        PluginCapabilities.WorkItemsRead, PluginCapabilities.WorkItemsWrite,
        PluginCapabilities.WorkItemsTransition, PluginCapabilities.WorkItemsAssign,
        PluginCapabilities.WorkItemsDelete, PluginCapabilities.CommentsWrite,
        PluginCapabilities.SprintsRead, PluginCapabilities.SprintsWrite,
        PluginCapabilities.GraphRead, PluginCapabilities.GraphWrite,
    ];

    private static string[] AllBut(string capability) => [.. AllCapabilities.Where(c => c != capability)];

    private static CancellationToken Ct => CancellationToken.None;

    // ---- Only-set-what-you-mean ----

    [Fact]
    public async Task An_update_touches_only_the_fields_it_sets()
    {
        // The failure a "hand me the whole DTO" API invites: a plugin setting the estimate blanks
        // the description because it round-tripped a DTO it didn't fill in.
        _cards.Add(10, Home, c =>
        {
            c.Title = "Original";
            c.Description = "Carefully written";
            c.Tags = ["backend"];
            c.DueDate = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc);
        });

        await Data().AsUser(Alice).WorkItems.UpdateAsync(10, new UpdateWorkItem { StoryPoints = 5 }, Ct);

        var sent = _cards.LastUpdate!;
        Assert.Equal(5, sent.StoryPoints);
        Assert.Equal("Original", sent.Title);
        Assert.Equal("Carefully written", sent.Description);
        Assert.Equal(["backend"], sent.Tags);
        Assert.Equal(new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc), sent.DueDate);
    }

    [Fact]
    public async Task Setting_a_field_to_null_clears_it_while_omitting_it_does_not()
    {
        _cards.Add(10, Home, c => c.DueDate = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc));
        var data = Data();

        await data.AsUser(Alice).WorkItems.UpdateAsync(10, new UpdateWorkItem { Title = "Renamed" }, Ct);
        Assert.NotNull(_cards.LastUpdate!.DueDate); // omitted - left alone

        await data.AsUser(Alice).WorkItems.UpdateAsync(10, new UpdateWorkItem { DueDate = (DateTime?)null }, Ct);
        Assert.Null(_cards.LastUpdate!.DueDate); // explicitly cleared
    }

    [Fact]
    public async Task An_update_cannot_move_state_or_assignee()
    {
        // Those have their own capabilities because they drive process and reassign people's work.
        // "May edit a title" must never quietly include them.
        var assignee = Guid.NewGuid();
        _cards.Add(10, Home, c =>
        {
            c.State = "In Progress";
            c.AssignedUserId = assignee;
        });

        await Data().AsUser(Alice).WorkItems.UpdateAsync(10, new UpdateWorkItem { Title = "Renamed" }, Ct);

        Assert.Equal("In Progress", _cards.LastUpdate!.State);
        Assert.Equal(assignee, _cards.LastUpdate!.AssignedUserId);
    }

    [Fact]
    public async Task An_update_that_sets_nothing_is_not_a_write()
    {
        _cards.Add(10, Home);

        var result = await Data().AsUser(Alice).WorkItems.UpdateAsync(10, new UpdateWorkItem(), Ct);

        Assert.NotNull(result);
        Assert.DoesNotContain("update:10", _cards.Calls); // no write, no audit row saying nothing happened
    }

    // ---- Each operation needs its own capability ----

    [Fact]
    public async Task Transitioning_needs_the_transition_capability()
    {
        _cards.Add(10, Home);
        var data = Data(AllBut(PluginCapabilities.WorkItemsTransition));

        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => data.AsUser(Alice).WorkItems.TransitionAsync(10, "Done", Ct));
        Assert.DoesNotContain(_cards.Calls, c => c.StartsWith("state:"));
    }

    [Fact]
    public async Task Assigning_needs_the_assign_capability()
    {
        _cards.Add(10, Home);
        var data = Data(AllBut(PluginCapabilities.WorkItemsAssign));

        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => data.AsUser(Alice).WorkItems.AssignAsync(10, Guid.NewGuid(), Ct));
    }

    [Fact]
    public async Task Deleting_needs_the_delete_capability()
    {
        _cards.Add(10, Home);
        var data = Data(AllBut(PluginCapabilities.WorkItemsDelete));

        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => data.AsUser(Alice).WorkItems.DeleteAsync(10, Ct));
        Assert.NotNull(await _cards.GetDtoAsync(10));
    }

    [Fact]
    public async Task Commenting_needs_the_comments_capability_but_reading_comments_only_needs_read()
    {
        _cards.Add(10, Home);
        var data = Data(AllBut(PluginCapabilities.CommentsWrite));

        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => data.AsUser(Alice).Comments.AddAsync(10, "hello", Ct));

        // Reading an item's comments is reading the item - no separate capability to grant.
        Assert.NotNull(await data.AsUser(Alice).Comments.GetForWorkItemAsync(10, Ct));
    }

    [Fact]
    public async Task Granted_operations_go_through_and_reach_the_core_service()
    {
        _cards.Add(10, Home);
        var scope = Data().AsUser(Alice);

        Assert.True(await scope.WorkItems.TransitionAsync(10, "Done", Ct));
        Assert.True(await scope.WorkItems.AssignAsync(10, Guid.NewGuid(), Ct));
        Assert.NotNull(await scope.Comments.AddAsync(10, "looks good", Ct));
        Assert.True(await scope.WorkItems.DeleteAsync(10, Ct));

        Assert.Contains("state:10:Done", _cards.Calls);
        Assert.Contains("assign:10", _cards.Calls);
        Assert.Contains("delete:10", _cards.Calls);
    }

    // ---- Authority follows the owning project ----

    [Fact]
    public async Task Authority_follows_the_item_not_the_project_the_plugin_is_working_in()
    {
        // Enabled in both, but the user can only edit Home. An item owned by Foreign is off limits
        // however the plugin reached it.
        _cards.Add(10, Home);
        _cards.Add(20, Foreign);
        var data = Data();

        await data.AsUser(Alice).WorkItems.UpdateAsync(10, new UpdateWorkItem { Title = "ok" }, Ct);
        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => data.AsUser(Alice).WorkItems.UpdateAsync(20, new UpdateWorkItem { Title = "nope" }, Ct));
    }

    [Fact]
    public async Task A_missing_item_is_not_found_rather_than_denied()
    {
        // The two answers must stay distinct: a plugin that can't tell them apart can't behave well.
        var scope = Data().AsUser(Alice);

        Assert.Null(await scope.WorkItems.GetAsync(999, Ct));
        Assert.Null(await scope.WorkItems.UpdateAsync(999, new UpdateWorkItem { Title = "x" }, Ct));
        Assert.False(await scope.WorkItems.DeleteAsync(999, Ct));
    }

    [Fact]
    public async Task An_item_cannot_be_moved_into_another_projects_sprint()
    {
        // Authorizing against the item's project alone would let a plugin walk it across a boundary
        // it was never authorized for.
        _cards.Add(10, Home);
        _sprints.Add(500, Foreign);

        Assert.False(await Data().AsUser(Alice).Sprints.SetWorkItemSprintAsync(10, 500, Ct));
        Assert.DoesNotContain(_cards.Calls, c => c.StartsWith("sprint:"));
    }

    // ---- Queries: scoped, never widened ----

    [Fact]
    public async Task An_unscoped_query_silently_excludes_what_the_caller_cannot_see()
    {
        _cards.Add(10, Home);
        _cards.Add(20, Foreign);
        var members = new FakeMemberService { CanRead = [Home], CanWrite = [Home] };

        var page = await Data(members: members).AsUser(Alice).WorkItems.QueryAsync(new WorkItemQuery(), Ct);

        // Narrowed, not refused - a search is scoped to what you can see, and finding nothing
        // somewhere you can't look isn't an error.
        Assert.Equal([Home], _cards.LastQuery!.ProjectIds);
        Assert.All(page.Items, i => Assert.Equal(Home, i.ProjectId));
    }

    [Fact]
    public async Task Naming_a_project_the_caller_cannot_see_is_refused_loudly()
    {
        // Naming it is an explicit ask, and an explicit ask deserves an explicit refusal rather than
        // silently returning nothing.
        _cards.Add(20, Foreign);

        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => Data().AsUser(Alice).WorkItems.QueryAsync(new WorkItemQuery { ProjectIds = [Foreign] }, Ct));
    }

    [Fact]
    public async Task A_query_with_no_user_must_name_its_projects()
    {
        // System-actor mode is granted per project, so "everywhere" would be the host guessing.
        var data = Data(systemActorIn: [Home]);

        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => data.AsPlugin().WorkItems.QueryAsync(new WorkItemQuery(), Ct));

        _cards.Add(10, Home);
        var page = await data.AsPlugin().WorkItems.QueryAsync(new WorkItemQuery { ProjectIds = [Home] }, Ct);
        Assert.Single(page.Items);
    }

    [Fact]
    public async Task A_query_is_capped_however_much_it_asks_for()
    {
        _cards.Add(10, Home);
        _cards.QueryTotal = 10_000;

        var page = await Data().AsUser(Alice).WorkItems
            .QueryAsync(new WorkItemQuery { Take = int.MaxValue }, Ct);

        Assert.Equal(PluginDataLimits.MaxPageSize, _cards.LastQuery!.Limit);
        // The total still tells the truth, so a caller knows to page rather than assuming it has all.
        Assert.Equal(10_000, page.Total);
    }

    // ---- Attribution ----

    [Fact]
    public async Task A_write_names_both_the_plugin_and_the_user_and_then_stops()
    {
        _cards.Add(10, Home);
        AuditActor? during = null;
        _cards.DuringUpdate = () => { during = _db.AuditActor; return Task.CompletedTask; };

        await Data().AsUser(Alice).WorkItems.UpdateAsync(10, new UpdateWorkItem { Title = "x" }, Ct);

        Assert.Equal(AuditSource.Plugin, during!.Source);
        Assert.Equal("Test plugin", during.PluginName);
        Assert.Equal("alice", during.UserId);
        // Restored afterwards: the same context serves the rest of the request and must not keep
        // blaming the plugin.
        Assert.Equal(AuditSource.System, _db.AuditActor.Source);
    }

    [Fact]
    public async Task A_plugin_acting_alone_writes_under_its_own_name()
    {
        _cards.Add(10, Home);
        AuditActor? during = null;
        _cards.DuringUpdate = () => { during = _db.AuditActor; return Task.CompletedTask; };

        var data = Data(systemActorIn: [Home]);
        await data.AsPlugin().WorkItems.UpdateAsync(10, new UpdateWorkItem { Title = "x" }, Ct);

        Assert.Equal("Test plugin", during!.PluginName);
        Assert.Equal("system", during.UserId); // no person to hold responsible

        // And the ordinary attribution matches: a card it creates is authored by the plugin, so the
        // UI never implies a human did something a robot did.
        await data.AsPlugin().WorkItems
            .CreateAsync(new CreateWorkItem { ProjectId = Home, Title = "Triaged automatically" }, Ct);
        var created = await _cards.GetDtoAsync(_cards.LastCreateId);
        Assert.Equal("Test plugin", created!.CreatedByName);
    }

    [Fact]
    public async Task A_created_item_is_attributed_to_the_acting_user()
    {
        await Data().AsUser(Alice).WorkItems
            .CreateAsync(new CreateWorkItem { ProjectId = Home, Title = "New work" }, Ct);

        Assert.Equal("New work", _cards.LastCreate!.Title);
        Assert.Contains($"create:{Home}", _cards.Calls);
    }

    [Fact]
    public async Task Change_origin_names_the_plugin_during_its_write_and_nobody_afterwards()
    {
        // What a lifecycle hook needs in order to decline to react to its own writes.
        _cards.Add(10, Home);
        var origin = new ChangeOrigin(_db);
        string? seen = null;
        _cards.DuringUpdate = () => { seen = origin.PluginName; return Task.CompletedTask; };

        await Data().AsUser(Alice).WorkItems.UpdateAsync(10, new UpdateWorkItem { Title = "x" }, Ct);

        Assert.Equal("Test plugin", seen);
        Assert.Null(origin.PluginName);
    }

    // ---- Rails ----

    [Fact]
    public async Task Writes_that_nest_into_a_loop_are_stopped()
    {
        // A write fires lifecycle hooks; a hook that writes fires more. Left alone that's an
        // infinite loop; here it's a clean error.
        _cards.Add(10, Home);
        var data = Data();
        var scope = data.AsUser(Alice);

        Exception? inner = null;
        _cards.DuringUpdate = async () =>
        {
            // Depth 2 is allowed, so nest twice to cross the line.
            _cards.DuringUpdate = async () =>
            {
                inner = await Record.ExceptionAsync(
                    () => scope.WorkItems.UpdateAsync(10, new UpdateWorkItem { Title = "third" }, Ct));
            };
            await scope.WorkItems.UpdateAsync(10, new UpdateWorkItem { Title = "second" }, Ct);
        };

        await scope.WorkItems.UpdateAsync(10, new UpdateWorkItem { Title = "first" }, Ct);

        var quota = Assert.IsType<PluginQuotaExceededException>(inner);
        Assert.Equal("write nesting depth", quota.Limit);
    }

    [Fact]
    public async Task The_budget_is_shared_across_every_scope_the_plugin_obtains()
    {
        // Otherwise a runaway loop escapes the ceiling by simply asking for another scope.
        _cards.Add(10, Home);
        var data = Data();

        for (var i = 0; i < PluginDataLimits.MaxWritesPerRequest; i++)
        {
            await data.AsUser(Alice).WorkItems.UpdateAsync(10, new UpdateWorkItem { Title = $"edit {i}" }, Ct);
        }

        var ex = await Assert.ThrowsAsync<PluginQuotaExceededException>(
            () => data.AsUser(Alice).WorkItems.UpdateAsync(10, new UpdateWorkItem { Title = "one too many" }, Ct));
        Assert.Equal("writes per request", ex.Limit);
    }

    [Fact]
    public async Task An_oversized_batch_is_refused_before_anything_is_written()
    {
        _cards.Add(10, Home);
        var ids = Enumerable.Range(1, PluginDataLimits.MaxBatchSize + 1).Select(i => (long)i).ToList();

        await Assert.ThrowsAsync<PluginQuotaExceededException>(
            () => Data().AsUser(Alice).WorkItems.UpdateManyAsync(ids, new UpdateWorkItem { Title = "x" }, Ct));
        Assert.Empty(_cards.Calls);
    }

    [Fact]
    public async Task A_batch_is_authorized_in_full_before_any_of_it_lands()
    {
        // Half a batch is worse than none: the caller has no way to know what took effect.
        _cards.Add(10, Home);
        _cards.Add(20, Foreign);

        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => Data().AsUser(Alice).WorkItems.UpdateManyAsync([10, 20], new UpdateWorkItem { Title = "x" }, Ct));
        Assert.Empty(_cards.Calls);
    }

    [Fact]
    public async Task A_permitted_batch_updates_every_item_that_exists()
    {
        _cards.Add(10, Home);
        _cards.Add(11, Home);

        var updated = await Data().AsUser(Alice).WorkItems
            .UpdateManyAsync([10, 11, 999], new UpdateWorkItem { StoryPoints = 3 }, Ct);

        Assert.Equal(2, updated.Count); // 999 doesn't exist - skipped, not fatal
        Assert.All(updated, c => Assert.Equal(3, c.StoryPoints));
    }

    // ---- The graph: the seam that used to check nothing ----

    [Fact]
    public async Task Attaching_a_reference_needs_the_graph_write_capability()
    {
        // IResourceGraph attaches links with NO permission check - it was written to trust the
        // calling plugin's controller. This is the check that used not to exist.
        var data = Data(AllBut(PluginCapabilities.GraphWrite));

        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => data.AsUser(Alice).Graph.AttachAsync(
                Home, "AGP-1", new AttachResourceDto { Input = "https://ci.example/job/1" }, Ct));
        Assert.Empty(_graph.Calls);
    }

    [Fact]
    public async Task Reading_the_graph_needs_the_graph_read_capability()
    {
        var data = Data(AllBut(PluginCapabilities.GraphRead));

        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => data.AsUser(Alice).Graph.ResolveAsync(Home, "AGP-1", Ct));
        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => data.AsUser(Alice).Graph.GetForSubjectAsync(Home, "agileplanner://pipeline/1", Ct));
        Assert.Empty(_graph.Calls);
    }

    [Fact]
    public async Task Graph_writes_are_refused_in_a_project_the_user_cannot_edit()
    {
        // graph:write granted, but Alice can only edit Home - the capability is a ceiling, not a
        // grant of the user's rights.
        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => Data().AsUser(Alice).Graph.AttachAsync(
                Foreign, "AGP-1", new AttachResourceDto { Input = "https://x" }, Ct));
    }

    [Fact]
    public async Task Refreshing_a_ref_is_authorized_against_the_project_that_owns_the_ref()
    {
        // A ref id carries no project, so the owner has to be resolved before deciding - the same
        // ownership rule as work items.
        _graph.AddRef(7);
        _resources.Add(7, Foreign);

        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => Data().AsUser(Alice).Graph.RefreshAsync(7, Ct));
        Assert.Empty(_graph.Calls);

        _resources.Add(8, Home);
        _graph.AddRef(8);
        Assert.NotNull(await Data().AsUser(Alice).Graph.RefreshAsync(8, Ct));
    }

    [Fact]
    public async Task Refreshing_a_ref_that_does_not_exist_is_not_found_rather_than_denied()
    {
        Assert.Null(await Data().AsUser(Alice).Graph.RefreshAsync(999, Ct));
    }

    [Fact]
    public async Task A_permitted_attach_reaches_the_graph_named_as_the_acting_user()
    {
        var link = await Data().AsUser(Alice).Graph.AttachAsync(
            Home, "AGP-1", new AttachResourceDto { Input = "https://ci.example/job/1" }, Ct);

        Assert.NotNull(link);
        Assert.Contains($"attach:{Home}:AGP-1", _graph.Calls);
        Assert.Equal("alice", _graph.LastCreatedBy);
    }

    [Fact]
    public async Task A_bearer_token_user_is_identified_by_preferred_username()
    {
        // Keycloak bearer tokens carry no name claim. Reading Identity.Name alone attributed writes
        // to "unknown" and reported an authenticated person as unidentified in denial logs.
        _cards.Add(10, Home);
        AuditActor? during = null;
        _cards.DuringUpdate = () => { during = _db.AuditActor; return Task.CompletedTask; };

        await Data(members: new FakeMemberService { CanRead = [Home], CanWrite = [Home] })
            .AsUser(BearerBob).WorkItems.UpdateAsync(10, new UpdateWorkItem { Title = "x" }, Ct);

        Assert.Equal("bob", during!.UserId);
    }

    [Fact]
    public async Task A_graph_write_counts_against_the_write_ceiling()
    {
        // Attaching is a write like any other; excluding it would leave a hole in the rail.
        var data = Data();
        for (var i = 0; i < PluginDataLimits.MaxWritesPerRequest; i++)
        {
            await data.AsUser(Alice).Graph.AttachAsync(
                Home, "AGP-1", new AttachResourceDto { Input = $"https://ci.example/{i}" }, Ct);
        }

        await Assert.ThrowsAsync<PluginQuotaExceededException>(
            () => data.AsUser(Alice).Graph.AttachAsync(
                Home, "AGP-1", new AttachResourceDto { Input = "https://one.too/many" }, Ct));
    }
}
