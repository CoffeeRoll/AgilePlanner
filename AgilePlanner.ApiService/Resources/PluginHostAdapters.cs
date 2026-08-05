using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.PluginSdk;
using System.Security.Claims;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Host implementations of the SDK's host-context contracts (Specs/PluginArchitecture.md §C) —
/// thin adapters over existing core services, registered once so every plugin gets them with no
/// per-plugin core edits.
/// </summary>
public sealed class ProjectAccessAdapter(IProjectMemberService _members) : IProjectAccess
{
    public Task<bool> CanAccessAsync(long projectId, ClaimsPrincipal? principal)
        => _members.CanAccessAsync(projectId, principal);

    public Task<bool> CanEditAsync(long projectId, ClaimsPrincipal? principal)
        => _members.CanEditAsync(projectId, principal);
}

/// <summary>SDK-visible view of <see cref="PluginGate"/> for plugin-side gating (e.g. a plugin's
/// own Run endpoint honoring its enable/disable switch).</summary>
public sealed class PluginGateAdapter(PluginGate _gate) : IPluginGate
{
    public bool IsEnabledForProject(object service, long projectId)
        => _gate.IsEnabledForProject(service, projectId);
}
