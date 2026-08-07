using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// The capability vocabulary a plugin declares and an administrator grants. Coarse and
/// operation-shaped on purpose — per-field grants are unmanageable and nobody can reason about them.
/// See Specs/PluginDataAccess.md §C.
/// </summary>
public static class PluginCapabilities
{
    public const string WorkItemsRead = "workitems:read";
    public const string WorkItemsWrite = "workitems:write";

    // Reserved for the broader surface (phase 4). Declared here so the vocabulary is defined in one
    // place and grants written today stay meaningful.
    public const string WorkItemsTransition = "workitems:transition";
    public const string WorkItemsAssign = "workitems:assign";
    public const string WorkItemsDelete = "workitems:delete";
    public const string CommentsWrite = "comments:write";
    public const string SprintsRead = "sprints:read";
    public const string SprintsWrite = "sprints:write";
    public const string GraphWrite = "graph:write";
    public const string ProjectsAdmin = "projects:admin";
}

/// <summary>Who a plugin is acting as for a given call.</summary>
public enum PluginActorKind
{
    /// <summary>A real user — the host caps the call at that user's own rights.</summary>
    User = 0,

    /// <summary>The plugin itself, with no user present (background work). Requires the target
    /// project to have opted in to system-actor mode.</summary>
    Plugin = 1,
}

/// <summary>
/// Thrown when an operation is refused. Deliberately an exception rather than a false/null return:
/// a refusal that can be ignored is a refusal that silently corrupts. (Not-found still returns
/// null/false — that is a different answer.)
/// </summary>
public sealed class PluginAccessDeniedException : Exception
{
    public PluginAccessDeniedException(string plugin, string capability, long projectId, string reason)
        : base($"Plugin '{plugin}' was denied '{capability}' on project {projectId}: {reason}")
    {
        Plugin = plugin;
        Capability = capability;
        ProjectId = projectId;
        Reason = reason;
    }

    public string Plugin { get; }
    public string Capability { get; }
    public long ProjectId { get; }
    public string Reason { get; }
}

/// <summary>
/// Entry point for plugin access to core data. Every call must declare who it acts as — there is no
/// ambient caller, because an implicit one is how permission checks get skipped.
/// </summary>
public interface IPluginData
{
    /// <summary>Act as the user behind the current request. The host re-runs the same checks core
    /// controllers use, so the plugin can never exceed what this user could do in the UI.</summary>
    IPluginDataScope AsUser(ClaimsPrincipal principal);

    /// <summary>Act as the plugin itself, with no user — for background work. Permitted only in
    /// projects whose admin has opted in to system-actor mode (default off).</summary>
    IPluginDataScope AsPlugin();
}

/// <summary>
/// The DI-safe handle a plugin injects. Generic on the plugin's own entry-point type so that two
/// plugins registering data access cannot collide in the container and end up sharing (or
/// borrowing) an identity.
/// </summary>
public interface IPluginData<TPlugin> : IPluginData where TPlugin : IAgilePlannerPlugin
{
}

/// <summary>Data operations bound to one caller context. Areas are added as capabilities land.</summary>
public interface IPluginDataScope
{
    IWorkItemData WorkItems { get; }
}

/// <summary>
/// Work-item reads and writes, authorized per call. Every method resolves the item's OWNING project
/// first and evaluates rights against that — visibility of a record from somewhere else never grants
/// authority over it (Specs/PluginDataAccess.md §B).
/// </summary>
public interface IWorkItemData
{
    /// <summary>The work item, or null when it does not exist. Requires
    /// <see cref="PluginCapabilities.WorkItemsRead"/>.</summary>
    /// <exception cref="PluginAccessDeniedException">The caller may not read it.</exception>
    Task<CardDto?> GetAsync(long cardId, CancellationToken ct);

    /// <summary>Sets the item's story points (clamped to ≥ 0), touching no other field. False when
    /// the item does not exist. Requires <see cref="PluginCapabilities.WorkItemsWrite"/>.</summary>
    /// <exception cref="PluginAccessDeniedException">The caller may not write it.</exception>
    Task<bool> SetStoryPointsAsync(long cardId, int points, CancellationToken ct);
}

/// <summary>Host-implemented; mints a data accessor bound to one plugin's identity.</summary>
public interface IPluginDataFactory
{
    IPluginData For(PluginIdentity identity);
}

/// <summary>Registration helper a plugin calls from its <see cref="PluginSetupContext"/>.</summary>
public static class PluginDataRegistration
{
    /// <summary>
    /// Registers <see cref="IPluginData{TPlugin}"/> bound to this plugin's host-issued identity.
    /// Call from <see cref="IAgilePlannerPluginWithContext.ConfigureServices"/>:
    /// <code>context.Services.AddPluginData&lt;MyPlugin&gt;(context.Identity);</code>
    /// </summary>
    public static IServiceCollection AddPluginData<TPlugin>(this IServiceCollection services, PluginIdentity identity)
        where TPlugin : IAgilePlannerPlugin
    {
        services.AddScoped<IPluginData<TPlugin>>(sp =>
            new PluginDataHandle<TPlugin>(sp.GetRequiredService<IPluginDataFactory>().For(identity)));
        return services;
    }
}

/// <summary>Type-distinct wrapper so each plugin's accessor is its own DI registration.</summary>
internal sealed class PluginDataHandle<TPlugin>(IPluginData _inner) : IPluginData<TPlugin>
    where TPlugin : IAgilePlannerPlugin
{
    public IPluginDataScope AsUser(ClaimsPrincipal principal) => _inner.AsUser(principal);
    public IPluginDataScope AsPlugin() => _inner.AsPlugin();
}
