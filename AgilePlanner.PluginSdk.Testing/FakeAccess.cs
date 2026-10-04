using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;

namespace AgilePlanner.PluginSdk.Testing;

/// <summary>
/// An <see cref="IProjectAccess"/> whose answers a test sets directly.
/// </summary>
/// <remarks>
/// Defaults to refusing everything. A permissive default would mean a plugin that never checks
/// rights passes its tests, which is the opposite of useful: the whole reason a plugin is handed
/// this interface is that it is expected to ask before acting.
/// </remarks>
public sealed class FakeProjectAccess : IProjectAccess
{
    private readonly HashSet<long> _readable = [];
    private readonly HashSet<long> _editable = [];
    private readonly HashSet<long> _administered = [];

    /// <summary>The id <see cref="ResolveUserIdAsync"/> returns. Null models an unresolvable caller.</summary>
    public Guid? UserId { get; set; } = Guid.NewGuid();

    public FakeProjectAccess CanRead(params long[] projectIds)
    {
        foreach (var id in projectIds)
        {
            _readable.Add(id);
        }
        return this;
    }

    /// <summary>Grants edit, and read with it - edit without read is not a state the host produces.</summary>
    public FakeProjectAccess CanEdit(params long[] projectIds)
    {
        foreach (var id in projectIds)
        {
            _editable.Add(id);
            _readable.Add(id);
        }
        return this;
    }

    /// <summary>Grants administration, and edit and read with it.</summary>
    public FakeProjectAccess IsAdmin(params long[] projectIds)
    {
        foreach (var id in projectIds)
        {
            _administered.Add(id);
        }
        return CanEdit(projectIds);
    }

    public Task<bool> CanAccessAsync(long projectId, ClaimsPrincipal? principal) =>
        Task.FromResult(_readable.Contains(projectId));

    public Task<bool> CanEditAsync(long projectId, ClaimsPrincipal? principal) =>
        Task.FromResult(_editable.Contains(projectId));

    public Task<bool> IsAdminAsync(long projectId, ClaimsPrincipal? principal) =>
        Task.FromResult(_administered.Contains(projectId));

    public Task<Guid?> ResolveUserIdAsync(ClaimsPrincipal? principal) => Task.FromResult(UserId);
}
