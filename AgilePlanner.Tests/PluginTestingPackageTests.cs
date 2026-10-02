using AgilePlanner.Dtos.Planner;
using AgilePlanner.PluginSdk;
using AgilePlanner.PluginSdk.Testing;

namespace AgilePlanner.Tests;

/// <summary>
/// The testing package a plugin author gets, tested the way one would use it.
/// </summary>
/// <remarks>
/// External authors had no harness at all (Specs/CodeQualityReview.md B5): no in-memory
/// <c>IPluginData</c>, no way to exercise a resource provider without a running instance.
///
/// These tests are also the worked example. The thing being demonstrated is not that a fake
/// returns data - it is that the fake REFUSES the same calls the host refuses, so a manifest that
/// under-declares its capabilities fails here rather than in an administrator's deployment, where
/// the author cannot see it and did not write the stack trace.
/// </remarks>
public class PluginTestingPackageTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static FakePluginData WithCards(params string[] granted)
    {
        var data = new FakePluginData(granted);
        data.Seed(new CardDto { Id = 1, ProjectId = 7, Title = "Fix the thing", Description = "why" });
        return data;
    }

    [Fact]
    public async Task A_granted_read_returns_the_item()
    {
        var data = WithCards(PluginCapabilities.WorkItemsRead);

        var card = await data.AsPlugin().WorkItems.GetAsync(1, None);

        Assert.Equal("Fix the thing", card!.Title);
    }

    /// <summary>
    /// The reason this package exists. Without the grant the host throws, so the fake throws.
    /// </summary>
    [Fact]
    public async Task An_ungranted_call_is_refused_exactly_as_the_host_refuses_it()
    {
        var data = WithCards(PluginCapabilities.WorkItemsRead); // read only

        var denied = await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => data.AsPlugin().WorkItems.DeleteAsync(1, None));

        // The message names the missing capability, because "access denied" alone sends an author
        // looking at their code rather than their manifest.
        Assert.Contains(PluginCapabilities.WorkItemsDelete, denied.Message);
        Assert.Equal(PluginCapabilities.WorkItemsDelete, denied.Capability);
    }

    /// <summary>
    /// Each capability is separate in the host, so each is separate here - a plugin granted writes
    /// cannot transition, assign or delete.
    /// </summary>
    [Theory]
    [InlineData(PluginCapabilities.WorkItemsTransition)]
    [InlineData(PluginCapabilities.WorkItemsAssign)]
    [InlineData(PluginCapabilities.WorkItemsDelete)]
    public async Task Write_does_not_imply_the_narrower_grants(string needed)
    {
        var data = WithCards(PluginCapabilities.WorkItemsWrite);
        var items = data.AsPlugin().WorkItems;

        Task Call() => needed switch
        {
            PluginCapabilities.WorkItemsTransition => items.TransitionAsync(1, "Closed", None),
            PluginCapabilities.WorkItemsAssign => items.AssignAsync(1, Guid.NewGuid(), None),
            _ => items.DeleteAsync(1, None),
        };

        var denied = await Assert.ThrowsAsync<PluginAccessDeniedException>(Call);
        Assert.Equal(needed, denied.Capability);
    }

    /// <summary>
    /// The host's two conventions, which are easy to get backwards: not found is null, not allowed
    /// throws. A plugin that treats them the same handles neither correctly.
    /// </summary>
    [Fact]
    public async Task Not_found_is_null_while_not_allowed_throws()
    {
        var data = WithCards(PluginCapabilities.WorkItemsRead);

        Assert.Null(await data.AsPlugin().WorkItems.GetAsync(999, None));
        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => data.AsPlugin().WorkItems.DeleteAsync(999, None));
    }

    /// <summary>
    /// Partial updates. A field the caller never mentioned keeps its value, which is not the same
    /// as one explicitly set to null - the distinction `Patch&lt;T&gt;` exists for.
    /// </summary>
    [Fact]
    public async Task An_update_leaves_fields_it_did_not_mention_alone()
    {
        var data = WithCards(PluginCapabilities.WorkItemsWrite);

        var updated = await data.AsPlugin().WorkItems.UpdateAsync(
            1, new UpdateWorkItem { Title = "Renamed" }, None);

        Assert.Equal("Renamed", updated!.Title);
        Assert.Equal("why", updated.Description);
    }

    [Fact]
    public async Task A_project_without_system_actor_mode_refuses_AsPlugin()
    {
        var data = WithCards(PluginCapabilities.WorkItemsRead);
        data.SystemActorAllowed = false;

        Assert.Throws<PluginAccessDeniedException>(() => data.AsPlugin());
    }

    [Fact]
    public async Task Calls_are_recorded_so_a_test_can_assert_what_a_plugin_did()
    {
        var data = WithCards(PluginCapabilities.WorkItemsRead);

        await data.AsPlugin().WorkItems.GetAsync(1, None);

        Assert.Contains("GetAsync", data.Calls);
    }

    // ---- the access fakes ----------------------------------------------------------------------

    /// <summary>
    /// Refusing by default is deliberate. A permissive default would let a plugin that never checks
    /// rights pass its tests, which is the opposite of what handing it this interface is for.
    /// </summary>
    [Fact]
    public async Task Project_access_refuses_everything_until_told_otherwise()
    {
        var access = new FakeProjectAccess();

        Assert.False(await access.CanAccessAsync(7, null));
        Assert.False(await access.CanEditAsync(7, null));
        Assert.False(await access.IsAdminAsync(7, null));
    }

    [Fact]
    public async Task Granting_edit_grants_read_with_it()
    {
        var access = new FakeProjectAccess().CanEdit(7);

        Assert.True(await access.CanAccessAsync(7, null));
        Assert.True(await access.CanEditAsync(7, null));
        Assert.False(await access.IsAdminAsync(7, null));
    }

    [Fact]
    public async Task Granting_admin_grants_edit_and_read_with_it()
    {
        var access = new FakeProjectAccess().IsAdmin(7);

        Assert.True(await access.CanAccessAsync(7, null));
        Assert.True(await access.CanEditAsync(7, null));
        Assert.True(await access.IsAdminAsync(7, null));
    }

    // The two below reference FakeWorkItemAccess, which is now obsolete and still published for
    // out-of-tree plugins mid-migration. What proves a shipped double still works has to reference
    // it, so the warning is suppressed here rather than the tests being deleted - the same trade
    // the host makes where it registers the obsolete seam (ApiService/Program.cs).
#pragma warning disable CS0618
    /// <summary>
    /// Invisible and absent are deliberately indistinguishable through this interface. Telling them
    /// apart would make it a way to probe for work items in projects the caller has no rights to.
    /// </summary>
    [Fact]
    public async Task An_unreadable_project_looks_the_same_as_a_missing_item()
    {
        var access = new FakeProjectAccess(); // grants nothing
        var items = new FakeWorkItemAccess(access)
            .Seed(new CardDto { Id = 1, ProjectId = 7, Title = "Secret" });

        Assert.Null(await items.GetAsync(7, 1, None));   // exists, not readable
        Assert.Null(await items.GetAsync(7, 999, None)); // does not exist
    }

    [Fact]
    public async Task A_readable_project_returns_its_items()
    {
        var access = new FakeProjectAccess().CanRead(7);
        var items = new FakeWorkItemAccess(access)
            .Seed(new CardDto { Id = 1, ProjectId = 7, Title = "Visible" });

        Assert.Equal("Visible", (await items.GetAsync(7, 1, None))!.Title);
    }
#pragma warning restore CS0618
}
