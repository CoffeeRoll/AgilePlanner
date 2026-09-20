using AgilePlanner.Dtos.Planner;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// The capability vocabulary a plugin declares and an administrator grants. Coarse and
/// operation-shaped on purpose - per-field grants are unmanageable and nobody can reason about them.
/// See Specs/PluginDataAccess.md section C.
/// </summary>
public static class PluginCapabilities
{
    /// <summary>
    /// Read work items and search within permitted projects.
    /// </summary>
    public const string WorkItemsRead = "workitems:read";

    /// <summary>
    /// Create and update work items - title, description, estimate, dates, tags, colour.
    /// Deliberately NOT state or assignee; those are separate below.
    /// </summary>
    public const string WorkItemsWrite = "workitems:write";

    /// <summary>
    /// Change workflow state. Separate because it drives process, reports and completion.
    /// </summary>
    public const string WorkItemsTransition = "workitems:transition";

    /// <summary>
    /// Change assignee. Separate because it reassigns people's work.
    /// </summary>
    public const string WorkItemsAssign = "workitems:assign";

    /// <summary>
    /// Delete work items. Separate, destructive, and rarely needed.
    /// </summary>
    public const string WorkItemsDelete = "workitems:delete";

    /// <summary>
    /// Post comments, attributed to the acting user or the plugin.
    /// </summary>
    public const string CommentsWrite = "comments:write";

    public const string SprintsRead = "sprints:read";

    /// <summary>
    /// Sprint membership and scheduling.
    /// </summary>
    public const string SprintsWrite = "sprints:write";

    /// <summary>
    /// Read the reference graph - resolve refs, list a subject's links.
    /// </summary>
    public const string GraphRead = "graph:read";

    /// <summary>
    /// Attach references. Split from reading for the same reason writing is split
    /// everywhere else: a plugin that shows links rarely needs to create them.
    /// </summary>
    public const string GraphWrite = "graph:write";

    // Reserved for a surface not yet built. Declared here so the vocabulary lives in one place and
    // grants written today stay meaningful.
    public const string ProjectsAdmin = "projects:admin";

    /// <summary>
    /// Capabilities that are never granted just because a plugin asked. Everything else a plugin
    /// declares is granted when it first loads - installing it IS the consent (see
    /// Specs/PluginDataAccess.md D3) - but these two stay off until an administrator says yes.
    /// </summary>
    /// <remarks>
    /// The line is drawn at <b>recoverability</b>, not at how powerful something sounds. A plugin
    /// that transitions or reassigns the wrong work item makes a mess someone can undo; one that
    /// deletes work items or rewrites project configuration may not. This is a guard against
    /// accidents, not attacks - an in-process plugin could reach the DbContext regardless - so it
    /// buys the thing accidents actually need: a human pause before the irreversible.
    /// </remarks>
    public static readonly string[] RequireExplicitApproval = [WorkItemsDelete, ProjectsAdmin];

    /// <summary>
    /// Whether this capability must be approved by hand rather than granted on install.
    /// </summary>
    public static bool NeedsExplicitApproval(string capability)
        => RequireExplicitApproval.Contains(capability, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Who a plugin is acting as for a given call.
/// </summary>
public enum PluginActorKind
{
    /// <summary>
    /// A real user - the host caps the call at that user's own rights.
    /// </summary>
    User = 0,

    /// <summary>
    /// The plugin itself, with no user present (background work). Requires the target
    /// project to have opted in to system-actor mode.
    /// </summary>
    Plugin = 1,
}

/// <summary>
/// Thrown when an operation is refused. Deliberately an exception rather than a false/null return:
/// a refusal that can be ignored is a refusal that silently corrupts. (Not-found still returns
/// null/false - that is a different answer.)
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
/// Entry point for plugin access to core data. Every call must declare who it acts as - there is no
/// ambient caller, because an implicit one is how permission checks get skipped.
/// </summary>
public interface IPluginData
{
    /// <summary>
    /// Act as the user behind the current request. The host re-runs the same checks core
    /// controllers use, so the plugin can never exceed what this user could do in the UI.
    /// </summary>
    IPluginDataScope AsUser(ClaimsPrincipal principal);

    /// <summary>
    /// Act as the plugin itself, with no user - for background work. Permitted only in
    /// projects whose admin has opted in to system-actor mode (default off).
    /// </summary>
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

/// <summary>
/// Data operations bound to one caller context. Areas are added as capabilities land.
/// </summary>
public interface IPluginDataScope
{
    IWorkItemData WorkItems { get; }
    ICommentData Comments { get; }
    ISprintData Sprints { get; }
    IGraphData Graph { get; }
}

/// <summary>
/// Work-item reads and writes, authorized per call. Every method resolves the item's OWNING project
/// first and evaluates rights against that - visibility of a record from somewhere else never grants
/// authority over it (Specs/PluginDataAccess.md section B).
/// </summary>
/// <remarks>
/// Two return conventions, and the difference matters: <b>not found</b> is null/false, <b>not
/// allowed</b> throws <see cref="PluginAccessDeniedException"/>. A refusal that can be ignored is a
/// refusal that silently corrupts.
/// </remarks>
public interface IWorkItemData
{
    /// <summary>
    /// The work item, or null when it does not exist. Requires
    /// <see cref="PluginCapabilities.WorkItemsRead"/>.
    /// </summary>
    /// <exception cref="PluginAccessDeniedException">The caller may not read it.</exception>
    Task<CardDto?> GetAsync(long cardId, CancellationToken ct);

    /// <summary>
    /// Searches work items. Scoped by the host to what the caller may already see, and capped -
    /// <c>AsUser</c> searches the user's own projects, <c>AsPlugin</c> searches only projects that
    /// opted in to system-actor mode, never the wider public or program surface.
    /// Requires <see cref="PluginCapabilities.WorkItemsRead"/>.
    /// </summary>
    Task<WorkItemPage> QueryAsync(WorkItemQuery query, CancellationToken ct);

    /// <summary>
    /// Creates a work item. Requires <see cref="PluginCapabilities.WorkItemsWrite"/>.
    /// </summary>
    /// <exception cref="PluginAccessDeniedException">The caller may not write to the project.</exception>
    Task<CardDto> CreateAsync(CreateWorkItem command, CancellationToken ct);

    /// <summary>
    /// Applies only the fields the command set. Null when the item does not exist.
    /// Requires <see cref="PluginCapabilities.WorkItemsWrite"/>.
    /// </summary>
    Task<CardDto?> UpdateAsync(long cardId, UpdateWorkItem command, CancellationToken ct);

    /// <summary>
    /// The same update applied to several items - one authorized, audited call rather than a
    /// thousand. Every item is authorized against its own owning project, so a batch spanning
    /// projects is refused as soon as one of them refuses. Returns the items that existed.
    /// Requires <see cref="PluginCapabilities.WorkItemsWrite"/>.
    /// </summary>
    /// <exception cref="PluginQuotaExceededException">More than <see cref="PluginDataLimits.MaxBatchSize"/> items.</exception>
    Task<IReadOnlyList<CardDto>> UpdateManyAsync(
        IReadOnlyList<long> cardIds, UpdateWorkItem command, CancellationToken ct);

    /// <summary>
    /// Shorthand for an estimate-only update. Points are clamped to >= 0.
    /// Requires <see cref="PluginCapabilities.WorkItemsWrite"/>.
    /// </summary>
    Task<bool> SetStoryPointsAsync(long cardId, int points, CancellationToken ct);

    /// <summary>
    /// Moves the item to a workflow state by name. False when the item does not exist or
    /// the state is not valid for it. Requires <see cref="PluginCapabilities.WorkItemsTransition"/>.
    /// </summary>
    Task<bool> TransitionAsync(long cardId, string state, CancellationToken ct);

    /// <summary>
    /// Assigns the item, or unassigns it with null. False when the item does not exist.
    /// Requires <see cref="PluginCapabilities.WorkItemsAssign"/>.
    /// </summary>
    Task<bool> AssignAsync(long cardId, Guid? userId, CancellationToken ct);

    /// <summary>
    /// Deletes the item. False when it does not exist.
    /// Requires <see cref="PluginCapabilities.WorkItemsDelete"/>.
    /// </summary>
    Task<bool> DeleteAsync(long cardId, CancellationToken ct);
}

/// <summary>
/// Comments on work items. The owning project is the work item's.
/// </summary>
public interface ICommentData
{
    /// <summary>
    /// The item's comments, oldest first. Null when the item does not exist. Reading
    /// comments is reading the item, so it requires <see cref="PluginCapabilities.WorkItemsRead"/>.
    /// </summary>
    Task<IReadOnlyList<CardCommentDto>?> GetForWorkItemAsync(long cardId, CancellationToken ct);

    /// <summary>
    /// Posts a comment, attributed to the acting user (or to the plugin under
    /// <c>AsPlugin</c>). Null when the item does not exist.
    /// Requires <see cref="PluginCapabilities.CommentsWrite"/>.
    /// </summary>
    Task<CardCommentDto?> AddAsync(long cardId, string body, CancellationToken ct);
}

/// <summary>
/// Sprint membership and scheduling.
/// </summary>
public interface ISprintData
{
    /// <summary>
    /// The project's sprints. Requires <see cref="PluginCapabilities.SprintsRead"/>.
    /// </summary>
    Task<IReadOnlyList<SprintDto>> GetByProjectAsync(long projectId, CancellationToken ct);

    /// <summary>
    /// The project's active sprint, if one is running.
    /// Requires <see cref="PluginCapabilities.SprintsRead"/>.
    /// </summary>
    Task<SprintDto?> GetActiveAsync(long projectId, CancellationToken ct);

    /// <summary>
    /// The sprint's work items. Null when the sprint does not exist.
    /// Requires <see cref="PluginCapabilities.SprintsRead"/> and
    /// <see cref="PluginCapabilities.WorkItemsRead"/> - it is both a sprint read and an item read.
    /// </summary>
    Task<IReadOnlyList<CardDto>?> GetWorkItemsAsync(long sprintId, CancellationToken ct);

    /// <summary>
    /// Moves a work item into a sprint, or out of every sprint with null. False when the
    /// item does not exist. The sprint must belong to the item's own project.
    /// Requires <see cref="PluginCapabilities.SprintsWrite"/>.
    /// </summary>
    Task<bool> SetWorkItemSprintAsync(long cardId, long? sprintId, CancellationToken ct);
}

/// <summary>
/// The reference graph, authorized per call - the same operations as <see cref="IResourceGraph"/>,
/// but through a caller context rather than trusting the calling plugin's controller to have checked.
/// </summary>
/// <remarks>
/// The subject is always identified by its canonical URI (e.g. <c>agileplanner://myfeature/{id}</c>)
/// or a full <see cref="ResourceDescriptor"/>, so a plugin's own entities can be first-class graph
/// nodes without core knowing the entity type.
/// </remarks>
public interface IGraphData
{
    /// <summary>
    /// Resolves raw input (a ref like "REQ-7", a URL, ...) to a preview without persisting
    /// anything. Null when no provider claims it.
    /// Requires <see cref="PluginCapabilities.GraphRead"/>.
    /// </summary>
    Task<ResourceRefDto?> ResolveAsync(long projectId, string input, CancellationToken ct);

    /// <summary>
    /// Every edge touching the subject node, both directions.
    /// Requires <see cref="PluginCapabilities.GraphRead"/>.
    /// </summary>
    Task<IReadOnlyList<ResourceLinkDto>> GetForSubjectAsync(long projectId, string subjectUri, CancellationToken ct);

    /// <summary>
    /// Re-reads live metadata for a stored ref through its provider (e.g. a build's current
    /// status). Null when the ref does not exist.
    /// Requires <see cref="PluginCapabilities.GraphRead"/>.
    /// </summary>
    Task<ResourceRefDto?> RefreshAsync(long refId, CancellationToken ct);

    /// <summary>
    /// Refs by browser URL - a batched lookup for list enrichment.
    /// Requires <see cref="PluginCapabilities.GraphRead"/>.
    /// </summary>
    Task<IReadOnlyDictionary<string, ResourceRefDto>> GetRefsByUrlsAsync(
        long projectId, IReadOnlyCollection<string> urls, CancellationToken ct);

    /// <summary>
    /// Upserts the subject's node and links it to the resolved input. Idempotent; null when
    /// nothing could resolve. Requires <see cref="PluginCapabilities.GraphWrite"/>.
    /// </summary>
    Task<ResourceLinkDto?> AttachAsync(
        long projectId, ResourceDescriptor subject, AttachResourceDto input, CancellationToken ct);

    /// <summary>
    /// As above, but the SUBJECT is itself resolved from raw input - so a plugin can link
    /// subjects owned elsewhere without describing them.
    /// Requires <see cref="PluginCapabilities.GraphWrite"/>.
    /// </summary>
    Task<ResourceLinkDto?> AttachAsync(
        long projectId, string subjectInput, AttachResourceDto input, CancellationToken ct);
}

/// <summary>
/// Host-implemented; mints a data accessor bound to one plugin's identity.
/// </summary>
public interface IPluginDataFactory
{
    IPluginData For(PluginIdentity identity);
}

/// <summary>
/// Registration helper a plugin calls from its <see cref="PluginSetupContext"/>.
/// </summary>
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

/// <summary>
/// Type-distinct wrapper so each plugin's accessor is its own DI registration.
/// </summary>
internal sealed class PluginDataHandle<TPlugin>(IPluginData _inner) : IPluginData<TPlugin>
    where TPlugin : IAgilePlannerPlugin
{
    public IPluginDataScope AsUser(ClaimsPrincipal principal) => _inner.AsUser(principal);
    public IPluginDataScope AsPlugin() => _inner.AsPlugin();
}
