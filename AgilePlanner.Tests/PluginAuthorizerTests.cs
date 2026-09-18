using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging.Abstractions;
using System.Security.Claims;

namespace AgilePlanner.Tests;

/// <summary>
/// The plugin data-access enforcement rule (Specs/PluginDataAccess.md section B). These pin the two
/// properties the whole design rests on:
/// <list type="number">
///   <item>a plugin acting AS A USER can never exceed that user's own rights;</item>
///   <item>authority follows the record's OWNING project - seeing a record from a program subtree,
///     a public project, or a graph link never confers rights over it.</item>
/// </list>
/// </summary>
public class PluginAuthorizerTests
{
    // A worked topology, mirroring the shapes core actually supports:
    //   1  the plugin's own project      - user is an editing member
    //   2  a sibling project             - user is not a member at all
    //   3  a child of a program          - user can READ via program membership, not edit
    //   4  a public project              - user can READ (public), not edit
    private const long OwnProject = 1, Sibling = 2, ProgramChild = 3, Public = 4;

    /// <summary>
    /// Encodes one scenario's answers; the real service's logic is exercised elsewhere.
    /// </summary>
    private sealed class FakeMembers : IProjectMemberService
    {
        public HashSet<long> CanRead { get; init; } = [];
        public HashSet<long> CanWrite { get; init; } = [];

        public Task<bool> CanAccessAsync(long projectId, ClaimsPrincipal? principal) => Task.FromResult(CanRead.Contains(projectId));
        public Task<bool> CanEditAsync(long projectId, ClaimsPrincipal? principal) => Task.FromResult(CanWrite.Contains(projectId));

        // Unused by the authorizer.
        public Task<IReadOnlyList<long>> AccessibleProjectIdsAsync(Guid userId) => throw new NotSupportedException();
        public Task<ProjectMemberDto?> AddAsync(long projectId, AddProjectMemberDto dto) => throw new NotSupportedException();
        public Task<bool> CanAccessAsync(long projectId, Guid userId) => throw new NotSupportedException();
        public Task<bool> CanPlanViaProgramAsync(long projectId, ClaimsPrincipal? principal) => throw new NotSupportedException();
        public Task EnsureCreatorAdminAsync(long projectId, Guid userId) => throw new NotSupportedException();
        public Task<ProjectRole?> GetRoleAsync(long projectId, Guid userId) => throw new NotSupportedException();
        public Task<bool> IsAdminAsync(long projectId, ClaimsPrincipal? principal) => throw new NotSupportedException();
        public Task<IReadOnlyList<ProjectMemberDto>> ListAsync(long projectId) => throw new NotSupportedException();
        public Task<bool> RemoveAsync(long projectId, Guid userId) => throw new NotSupportedException();
        public Task<Guid?> ResolveUserIdAsync(ClaimsPrincipal? principal) => Task.FromResult<Guid?>(Guid.Empty);
        public Task<bool> UpdateRoleAsync(long projectId, Guid userId, int role) => throw new NotSupportedException();
    }

    private sealed class FakeEnablement(params long[] enabledIn) : IPluginEnablement
    {
        private readonly HashSet<long> _enabled = [.. enabledIn];
        public bool IsEnabledForProject(string pluginName, long projectId) => _enabled.Contains(projectId);
    }

    private sealed class FakeGrants(bool capability = true, params long[] systemActorProjects) : IPluginGrantStore
    {
        private readonly HashSet<long> _systemActor = [.. systemActorProjects];
        public Task<bool> HasCapabilityAsync(string p, long projectId, string c, CancellationToken ct) => Task.FromResult(capability);
        public Task<bool> IsSystemActorAllowedAsync(string p, long projectId, CancellationToken ct)
            => Task.FromResult(_systemActor.Contains(projectId));
    }

    /// <summary>
    /// The user of the worked topology: edits project 1, reads 3 and 4, can't see 2.
    /// </summary>
    private static FakeMembers TopologyUser() => new()
    {
        CanWrite = [OwnProject],
        CanRead = [OwnProject, ProgramChild, Public],
    };

    private static PluginAuthorizer Authorizer(
        IProjectMemberService members, IPluginEnablement enablement, IPluginGrantStore grants)
        => new(members, enablement, grants, NullLogger<PluginAuthorizer>.Instance);

    private static PluginIdentity Plugin() => new("Test plugin", "AgilePlanner.Plugins.Test");

    private static readonly ClaimsPrincipal SomeUser = new(new ClaimsIdentity([new Claim("preferred_username", "alice")]));

    private static Task Ensure(PluginAuthorizer a, PluginCaller caller, long projectId, bool isWrite) =>
        a.EnsureAsync(Plugin(), caller, isWrite ? PluginCapabilities.WorkItemsWrite : PluginCapabilities.WorkItemsRead,
            projectId, isWrite, CancellationToken.None);

    // ---- AsUser: capped by the user ----

    [Fact]
    public async Task AsUser_allows_a_write_where_the_user_can_edit()
    {
        var a = Authorizer(TopologyUser(), new FakeEnablement(OwnProject), new FakeGrants());
        await Ensure(a, PluginCaller.User(SomeUser), OwnProject, isWrite: true);
    }

    [Fact]
    public async Task AsUser_refuses_a_write_where_the_user_can_only_read()
    {
        // Program-subtree and public-project visibility are READ rights. A plugin must not turn
        // "can see it" into "can change it" - the core case this design exists to prevent.
        var a = Authorizer(TopologyUser(), new FakeEnablement(OwnProject, ProgramChild, Public), new FakeGrants());

        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => Ensure(a, PluginCaller.User(SomeUser), ProgramChild, isWrite: true));
        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => Ensure(a, PluginCaller.User(SomeUser), Public, isWrite: true));
    }

    [Fact]
    public async Task AsUser_allows_reads_the_user_may_make_and_refuses_the_rest()
    {
        var a = Authorizer(TopologyUser(), new FakeEnablement(OwnProject, Sibling, ProgramChild, Public), new FakeGrants());

        await Ensure(a, PluginCaller.User(SomeUser), ProgramChild, isWrite: false);
        await Ensure(a, PluginCaller.User(SomeUser), Public, isWrite: false);
        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => Ensure(a, PluginCaller.User(SomeUser), Sibling, isWrite: false));
    }

    // ---- Ownership, not visibility ----

    [Fact]
    public async Task Rights_are_evaluated_against_the_projects_own_id_not_the_plugins_home_project()
    {
        // The authorizer is only ever handed the OWNING project of the target record. Being enabled
        // and permitted in project 1 must not carry over to a record owned by project 2.
        var a = Authorizer(TopologyUser(), new FakeEnablement(OwnProject, Sibling), new FakeGrants());

        await Ensure(a, PluginCaller.User(SomeUser), OwnProject, isWrite: true);
        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => Ensure(a, PluginCaller.User(SomeUser), Sibling, isWrite: true));
    }

    [Fact]
    public async Task Denies_everything_in_a_project_where_the_plugin_is_disabled()
    {
        // Enabled only in project 1; the user could otherwise edit it.
        var members = new FakeMembers { CanWrite = [OwnProject, Sibling], CanRead = [OwnProject, Sibling] };
        var a = Authorizer(members, new FakeEnablement(OwnProject), new FakeGrants());

        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => Ensure(a, PluginCaller.User(SomeUser), Sibling, isWrite: true));
    }

    [Fact]
    public async Task Denies_when_the_capability_was_not_granted()
    {
        var a = Authorizer(TopologyUser(), new FakeEnablement(OwnProject), new FakeGrants(capability: false));

        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => Ensure(a, PluginCaller.User(SomeUser), OwnProject, isWrite: true));
    }

    // ---- AsPlugin: needs the project's explicit opt-in ----

    [Fact]
    public async Task AsPlugin_is_denied_without_the_projects_system_actor_opt_in()
    {
        // Default off (D1): a plugin acting with no user has no human's rights to bound it, so the
        // project must say yes explicitly - even where a user could have done the same thing.
        var a = Authorizer(TopologyUser(), new FakeEnablement(OwnProject), new FakeGrants());

        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => Ensure(a, PluginCaller.Plugin(), OwnProject, isWrite: true));
    }

    [Fact]
    public async Task AsPlugin_is_allowed_only_in_projects_that_opted_in()
    {
        // Opted in for project 1 only. Project 2 stays denied even though the plugin is enabled
        // there - consent does not travel across projects (D2).
        var a = Authorizer(TopologyUser(), new FakeEnablement(OwnProject, Sibling),
            new FakeGrants(capability: true, systemActorProjects: OwnProject));

        await Ensure(a, PluginCaller.Plugin(), OwnProject, isWrite: true);
        await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => Ensure(a, PluginCaller.Plugin(), Sibling, isWrite: true));
    }

    [Fact]
    public async Task AsPlugin_ignores_the_acting_users_rights_entirely()
    {
        // No user is involved, so a project the "current" user couldn't touch is still reachable
        // once that project opted in - and one they COULD touch is not, without the opt-in.
        var noRights = new FakeMembers();
        var a = Authorizer(noRights, new FakeEnablement(ProgramChild),
            new FakeGrants(capability: true, systemActorProjects: ProgramChild));

        await Ensure(a, PluginCaller.Plugin(), ProgramChild, isWrite: true);
    }

    [Fact]
    public async Task Denial_carries_the_plugin_capability_and_project_for_diagnosis()
    {
        var a = Authorizer(TopologyUser(), new FakeEnablement(OwnProject), new FakeGrants());

        var ex = await Assert.ThrowsAsync<PluginAccessDeniedException>(
            () => Ensure(a, PluginCaller.Plugin(), OwnProject, isWrite: true));

        Assert.Equal("Test plugin", ex.Plugin);
        Assert.Equal(PluginCapabilities.WorkItemsWrite, ex.Capability);
        Assert.Equal(OwnProject, ex.ProjectId);
        Assert.False(string.IsNullOrWhiteSpace(ex.Reason));
    }
}
