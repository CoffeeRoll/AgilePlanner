using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.PluginSdk;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Host implementations of the SDK's host-context contracts (Specs/PluginArchitecture.md section C) -
/// thin adapters over existing core services, registered once so every plugin gets them with no
/// per-plugin core edits.
/// </summary>
public sealed class ProjectAccessAdapter(IProjectMemberService _members) : IProjectAccess
{
    public Task<bool> CanAccessAsync(long projectId, ClaimsPrincipal? principal)
        => _members.CanAccessAsync(projectId, principal);

    public Task<bool> CanEditAsync(long projectId, ClaimsPrincipal? principal)
        => _members.CanEditAsync(projectId, principal);

    public Task<bool> IsAdminAsync(long projectId, ClaimsPrincipal? principal)
        => _members.IsAdminAsync(projectId, principal);

    public Task<Guid?> ResolveUserIdAsync(ClaimsPrincipal? principal)
        => _members.ResolveUserIdAsync(principal);
}
