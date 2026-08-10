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

    /// <summary>
    /// The acting person's name, however the token spells it - null when no user is acting.
    /// </summary>
    /// <remarks>Defined once because the audit trail and the denial log disagreeing about who
    /// someone is helps nobody: bearer tokens often carry no <c>Identity.Name</c>, and reading only
    /// that made denials report an authenticated user as unidentified.</remarks>
    public string? UserName =>
        Principal?.Identity?.Name ?? Principal?.FindFirst("preferred_username")?.Value;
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
/// <remarks>Implemented by <see cref="PluginGrantStore"/>: system-tier approval in SystemSettings,
/// per-project narrowing and the system-actor opt-in in Project.PluginConfig.</remarks>
public interface IPluginGrantStore
{
    /// <summary>Whether this plugin may use the capability in this project.</summary>
    Task<bool> HasCapabilityAsync(string pluginName, long projectId, string capability, CancellationToken ct);

    /// <summary>Whether this PROJECT has opted in to letting the plugin act with no user present.
    /// Default off - see D1/D2.</summary>
    Task<bool> IsSystemActorAllowedAsync(string pluginName, long projectId, CancellationToken ct);
}

/// <summary>
/// The single place plugin data access is authorized. Everything a plugin can reach funnels through
/// <see cref="EnsureAsync"/>, so there is exactly one implementation of the rule to review - and one
/// place a future operation can forget to call, which is why the data accessor never touches a core
/// service directly.
/// </summary>
/// <remarks>
/// The rule (Specs/PluginDataAccess.md section B):
/// <code>
/// effective = capability granted
///             AND plugin enabled for that project
///             AND ( AsUser  -> the acting user's own rights
///                 | AsPlugin -> project opted in to system-actor )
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
        var refusal = await EvaluateAsync(plugin, caller, capability, projectId, isWrite, ct);
        if (refusal is not null)
        {
            throw Deny(plugin, caller, capability, projectId, refusal);
        }
    }

    /// <summary>
    /// The same rule, answered rather than thrown - for scoping a search, where "you can't see that
    /// project" means *exclude it*, not *fail the search*. Explicitly naming a project still uses
    /// <see cref="EnsureAsync"/>, so an explicit ask still gets an explicit refusal.
    /// </summary>
    public async Task<bool> IsAllowedAsync(
        PluginIdentity plugin,
        PluginCaller caller,
        string capability,
        long projectId,
        bool isWrite,
        CancellationToken ct)
        => await EvaluateAsync(plugin, caller, capability, projectId, isWrite, ct) is null;

    /// <summary>The one implementation of the rule. Returns the reason for refusal, or null when
    /// permitted.</summary>
    private async Task<string?> EvaluateAsync(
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
            return "the plugin is disabled for this project";
        }

        // 2. Was the capability granted?
        if (!await _grants.HasCapabilityAsync(plugin.Name, projectId, capability, ct))
        {
            return "the capability has not been granted";
        }

        // 3. Does the actor have standing?
        switch (caller.Kind)
        {
            case PluginActorKind.User:
                // Capped by the human: the plugin is a narrower path than the UI, never a wider one.
                var permitted = isWrite
                    ? await _members.CanEditAsync(projectId, caller.Principal)
                    : await _members.CanAccessAsync(projectId, caller.Principal);
                return permitted
                    ? null
                    : isWrite ? "the acting user cannot edit this project"
                              : "the acting user cannot access this project";

            case PluginActorKind.Plugin:
                // No human bounds this, so the project must have said yes explicitly.
                return await _grants.IsSystemActorAllowedAsync(plugin.Name, projectId, ct)
                    ? null
                    : "this project has not opted in to letting the plugin act without a user";

            default:
                return "unknown actor kind";
        }
    }

    private PluginAccessDeniedException Deny(
        PluginIdentity plugin, PluginCaller caller, string capability, long projectId, string reason)
    {
        // Denials are a signal worth surfacing: a plugin repeatedly failing checks is either
        // misconfigured or doing something it shouldn't. Naming the user too, since "as whom" is
        // half of what makes a denial legible.
        _logger.LogWarning(
            "Plugin '{Plugin}' denied '{Capability}' on project {ProjectId} (acting as {Actor}): {Reason}",
            plugin.Name, capability, projectId,
            caller.Kind == PluginActorKind.User
                ? caller.UserName ?? "an unidentified user"
                : "itself, with no user",
            reason);
        return new PluginAccessDeniedException(plugin.Name, capability, projectId, reason);
    }
}
