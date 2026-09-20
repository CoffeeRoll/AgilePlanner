using AgilePlanner.ApiService.Services;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using System.Security.Claims;

namespace AgilePlanner.Tests;

/// <summary>
/// "I could not work out which project this belongs to" must mean denied.
/// </summary>
/// <remarks>
/// Controllers reach a project indirectly - through a card, a board, a resource ref - and that
/// resolution returns <c>long?</c>. Seventeen call sites spelled the null case out by hand
/// (Specs/CodeQualityReview.md C4); it now lives in one extension per check.
///
/// Consolidating a guard concentrates it: one wrong <c>is not null</c> here is every one of those
/// seventeen gates at once, and it would still compile, still pass every controller test that uses
/// a real id, and only open up on the path where something was not found. So the null case is
/// pinned directly rather than trusted to the callers' own tests.
/// </remarks>
public class ProjectAccessExtensionsTests
{
    private const long ProjectId = 42;

    /// <summary>
    /// Says yes to everything. Any "denied" observed in these tests therefore came from the null
    /// handling under test, not from the underlying check.
    /// </summary>
    private sealed class PermissiveMembers : IProjectMemberService
    {
        public int Calls { get; private set; }

        public Task<bool> CanAccessAsync(long projectId, ClaimsPrincipal? principal) => Yes();
        public Task<bool> CanEditAsync(long projectId, ClaimsPrincipal? principal) => Yes();
        public Task<bool> IsAdminAsync(long projectId, ClaimsPrincipal? principal) => Yes();

        private Task<bool> Yes()
        {
            Calls++;
            return Task.FromResult(true);
        }

        public Task<bool> CanAccessAsync(long projectId, Guid userId) => Task.FromResult(true);
        public Task<bool> CanPlanViaProgramAsync(long projectId, ClaimsPrincipal? principal) => Task.FromResult(true);
        public Task<IReadOnlyList<long>> AccessibleProjectIdsAsync(Guid userId) =>
            Task.FromResult<IReadOnlyList<long>>([]);
        public Task<ProjectMemberDto?> AddAsync(long projectId, AddProjectMemberDto dto) =>
            Task.FromResult<ProjectMemberDto?>(null);
        public Task EnsureCreatorAdminAsync(long projectId, Guid userId) => Task.CompletedTask;
        public Task<ProjectRole?> GetRoleAsync(long projectId, Guid userId) =>
            Task.FromResult<ProjectRole?>(null);
        public Task<IReadOnlyList<ProjectMemberDto>> ListAsync(long projectId) =>
            Task.FromResult<IReadOnlyList<ProjectMemberDto>>([]);
        public Task<bool> RemoveAsync(long projectId, Guid userId) => Task.FromResult(true);
        public Task<Guid?> ResolveUserIdAsync(ClaimsPrincipal? principal) =>
            Task.FromResult<Guid?>(Guid.Empty);
        public Task<bool> UpdateRoleAsync(long projectId, Guid userId, int role) => Task.FromResult(true);
    }

    private static readonly ClaimsPrincipal Caller = new(new ClaimsIdentity());

    [Fact]
    public async Task An_unresolved_project_is_denied_read_access()
        => Assert.False(await new PermissiveMembers().CanAccessAsync((long?)null, Caller));

    [Fact]
    public async Task An_unresolved_project_is_denied_edit_access()
        => Assert.False(await new PermissiveMembers().CanEditAsync((long?)null, Caller));

    [Fact]
    public async Task An_unresolved_project_is_denied_admin_access()
        => Assert.False(await new PermissiveMembers().IsAdminAsync((long?)null, Caller));

    /// <summary>
    /// Short-circuiting matters beyond the answer: the underlying check would be asked about a
    /// project id that does not exist, and a permissive implementation might well say yes.
    /// </summary>
    [Fact]
    public async Task A_null_project_never_reaches_the_underlying_check()
    {
        var members = new PermissiveMembers();

        await members.CanAccessAsync((long?)null, Caller);
        await members.CanEditAsync((long?)null, Caller);
        await members.IsAdminAsync((long?)null, Caller);

        Assert.Equal(0, members.Calls);
    }

    [Fact]
    public async Task A_resolved_project_is_passed_through_to_the_real_check()
    {
        var members = new PermissiveMembers();

        Assert.True(await members.CanAccessAsync((long?)ProjectId, Caller));
        Assert.True(await members.CanEditAsync((long?)ProjectId, Caller));
        Assert.True(await members.IsAdminAsync((long?)ProjectId, Caller));
        Assert.Equal(3, members.Calls);
    }

    /// <summary>
    /// A denial from the service still denies. Otherwise the extension would be converting every
    /// resolved project into a grant, which the tests above could not tell apart.
    /// </summary>
    [Fact]
    public async Task A_resolved_project_that_the_service_refuses_is_still_denied()
    {
        var members = new DenyAll();

        Assert.False(await members.CanAccessAsync((long?)ProjectId, Caller));
        Assert.False(await members.CanEditAsync((long?)ProjectId, Caller));
        Assert.False(await members.IsAdminAsync((long?)ProjectId, Caller));
    }

    private sealed class DenyAll : IProjectMemberService
    {
        public Task<bool> CanAccessAsync(long projectId, ClaimsPrincipal? principal) => Task.FromResult(false);
        public Task<bool> CanEditAsync(long projectId, ClaimsPrincipal? principal) => Task.FromResult(false);
        public Task<bool> IsAdminAsync(long projectId, ClaimsPrincipal? principal) => Task.FromResult(false);
        public Task<bool> CanAccessAsync(long projectId, Guid userId) => Task.FromResult(false);
        public Task<bool> CanPlanViaProgramAsync(long projectId, ClaimsPrincipal? principal) => Task.FromResult(false);
        public Task<IReadOnlyList<long>> AccessibleProjectIdsAsync(Guid userId) =>
            Task.FromResult<IReadOnlyList<long>>([]);
        public Task<ProjectMemberDto?> AddAsync(long projectId, AddProjectMemberDto dto) =>
            Task.FromResult<ProjectMemberDto?>(null);
        public Task EnsureCreatorAdminAsync(long projectId, Guid userId) => Task.CompletedTask;
        public Task<ProjectRole?> GetRoleAsync(long projectId, Guid userId) =>
            Task.FromResult<ProjectRole?>(null);
        public Task<IReadOnlyList<ProjectMemberDto>> ListAsync(long projectId) =>
            Task.FromResult<IReadOnlyList<ProjectMemberDto>>([]);
        public Task<bool> RemoveAsync(long projectId, Guid userId) => Task.FromResult(false);
        public Task<Guid?> ResolveUserIdAsync(ClaimsPrincipal? principal) =>
            Task.FromResult<Guid?>(Guid.Empty);
        public Task<bool> UpdateRoleAsync(long projectId, Guid userId, int role) => Task.FromResult(false);
    }

    /// <summary>
    /// The extensions must not shadow the service's own <c>long</c> overloads. C# prefers an
    /// instance method to an extension method, so this is a property of the language rather than of
    /// the code - but it is the assumption that made the change safe to apply to 17 call sites
    /// mechanically, so it is worth stating where a future reader can see it.
    /// </summary>
    [Fact]
    public async Task A_plain_long_still_binds_to_the_service_itself()
    {
        var members = new PermissiveMembers();
        long definitelyLong = ProjectId;

        Assert.True(await members.CanAccessAsync(definitelyLong, Caller));
        Assert.Equal(1, members.Calls);
    }
}
