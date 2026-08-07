using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>Who a plugin call is acting as. Constructed by the data accessor, never by plugins.</summary>
public sealed record PluginCaller(PluginActorKind Kind, ClaimsPrincipal? Principal)
{
    public static PluginCaller User(ClaimsPrincipal principal) => new(PluginActorKind.User, principal);
    public static PluginCaller Plugin() => new(PluginActorKind.Plugin, null);
}

/// <summary>Whether a plugin is switched on for a project. Narrow interface over
/// <see cref="PluginGate"/> so the authorizer is unit-testable without a DbContext.</summary>
public interface IPluginEnablement
{
    bool IsEnabledForProject(string pluginName, long projectId);
}

public sealed class PluginEnablementAdapter(PluginGate _gate) : IPluginEnablement
{
    public bool IsEnabledForProject(string pluginName, long projectId)
        => _gate.IsPluginEnabledForProject(pluginName, projectId);
}

/// <summary>
/// The capability grants and system-actor opt-ins an administrator has made.
/// </summary>
/// <remarks>
/// Phase 2 of Specs/PluginDataAccess.md replaces the phase-1 implementation with real storage plus
/// the approval UI. The interface exists now so the authorizer is written against the final shape.
/// </remarks>
public interface IPluginGrantStore
{
    /// <summary>Whether this plugin may use the capability in this project.</summary>
    Task<bool> HasCapabilityAsync(string pluginName, long projectId, string capability, CancellationToken ct);

    /// <summary>Whether this PROJECT has opted in to letting the plugin act with no user present.
    /// Default off — see D1/D2.</summary>
    Task<bool> IsSystemActorAllowedAsync(string pluginName, long projectId, CancellationToken ct);
}

/// <summary>
/// Phase-1 grant store. Capabilities are allowed (the exposed surface is exactly the two operations
/// plugins already had, so this grants no new powers), and system-actor mode is DENIED outright
/// because the per-project opt-in it requires has no storage or UI until phase 2. Failing closed
/// here means the risky mode cannot be reached during the intermediate state.
/// </summary>
public sealed class Phase1PluginGrantStore : IPluginGrantStore
{
    public Task<bool> HasCapabilityAsync(string pluginName, long projectId, string capability, CancellationToken ct)
        => Task.FromResult(true);

    public Task<bool> IsSystemActorAllowedAsync(string pluginName, long projectId, CancellationToken ct)
        => Task.FromResult(false);
}

/// <summary>
/// The single place plugin data access is authorized. Everything a plugin can reach funnels through
/// <see cref="EnsureAsync"/>, so there is exactly one implementation of the rule to review — and one
/// place a future operation can forget to call, which is why the data accessor never touches a core
/// service directly.
/// </summary>
/// <remarks>
/// The rule (Specs/PluginDataAccess.md §B):
/// <code>
/// effective = capability granted ∩ plugin enabled for that project ∩
///             ( AsUser  → the acting user's own rights
///             | AsPlugin → project opted in to system-actor )
/// </code>
/// Authority always follows the record's OWNING project: seeing a record from elsewhere (a program
/// subtree, a public project, a graph link) never confers rights over it.
/// </remarks>
public sealed class PluginAuthorizer(
    IProjectMemberService _members,
    IPluginEnablement _enablement,
    IPluginGrantStore _grants,
    ILogger<PluginAuthorizer> _logger)
{
    /// <summary>Authorizes one operation, or throws. <paramref name="projectId"/> MUST be the
    /// owning project of the target record, resolved before this call.</summary>
    public async Task EnsureAsync(
        PluginIdentity plugin,
        PluginCaller caller,
        string capability,
        long projectId,
        bool isWrite,
        CancellationToken ct)
    {
        // 1. Is the plugin switched on here at all?
        if (!_enablement.IsEnabledForProject(plugin.Name, projectId))
        {
            throw Deny(plugin, capability, projectId, "the plugin is disabled for this project");
        }

        // 2. Was the capability granted?
        if (!await _grants.HasCapabilityAsync(plugin.Name, projectId, capability, ct))
        {
            throw Deny(plugin, capability, projectId, "the capability has not been granted");
        }

        // 3. Does the actor have standing?
        switch (caller.Kind)
        {
            case PluginActorKind.User:
                // Capped by the human: the plugin is a narrower path than the UI, never a wider one.
                var permitted = isWrite
                    ? await _members.CanEditAsync(projectId, caller.Principal)
                    : await _members.CanAccessAsync(projectId, caller.Principal);
                if (!permitted)
                {
                    throw Deny(plugin, capability, projectId,
                        isWrite ? "the acting user cannot edit this project" : "the acting user cannot access this project");
                }
                break;

            case PluginActorKind.Plugin:
                // No human bounds this, so the project must have said yes explicitly.
                if (!await _grants.IsSystemActorAllowedAsync(plugin.Name, projectId, ct))
                {
                    throw Deny(plugin, capability, projectId,
                        "this project has not opted in to letting the plugin act without a user");
                }
                break;

            default:
                throw Deny(plugin, capability, projectId, "unknown actor kind");
        }
    }

    private PluginAccessDeniedException Deny(
        PluginIdentity plugin, string capability, long projectId, string reason)
    {
        // Denials are a signal worth surfacing: a plugin repeatedly failing checks is either
        // misconfigured or doing something it shouldn't.
        _logger.LogWarning("Plugin '{Plugin}' denied '{Capability}' on project {ProjectId}: {Reason}",
            plugin.Name, capability, projectId, reason);
        return new PluginAccessDeniedException(plugin.Name, capability, projectId, reason);
    }
}
