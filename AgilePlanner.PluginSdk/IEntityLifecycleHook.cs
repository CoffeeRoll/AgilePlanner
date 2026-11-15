using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// The kinds of thing a lifecycle event can be about.
/// </summary>
/// <remarks>
/// Constants rather than an enum, deliberately. An enum would mean that raising an event for a new
/// kind of thing is a change to this contract, which is the problem this interface exists to
/// solve: before it, cards were the only entity a plugin could observe, and adding sprints would
/// have meant a new interface.
/// <para>
/// A string also lets a PLUGIN raise events about its own entities, which an enum in core could
/// never express. Namespace those with the plugin's key, e.g. "jenkins:pipeline".
/// </para>
/// <para>
/// Core raises events for <see cref="Card"/> and <see cref="Sprint"/> today. The other kinds
/// are named for when it does, and a hook that asks only for those hears nothing yet.
/// </para>
/// </remarks>
public static class EntityKinds
{
    public const string Card = "card";
    public const string Sprint = "sprint";
    public const string Project = "project";
    public const string Requirement = "requirement";
    public const string TestRun = "testrun";
    public const string Comment = "comment";
    public const string Membership = "membership";
}

/// <summary>
/// What happened to it.
/// </summary>
public enum EntityLifecycleEvent
{
    Created = 0,
    Updated = 1,
    Deleted = 2,

    /// <summary>
    /// A state transition that is not a field edit: a sprint starting, a test run finishing. The
    /// meaning is per entity kind and carried in <see cref="EntityLifecycleContext.Transition"/>.
    /// </summary>
    /// <remarks>
    /// Separate from <see cref="Updated"/> because the interesting integrations are almost all
    /// transitions. A notification plugin wants "the sprint completed", not "somebody saved the
    /// sprint", and making it infer one from the other means diffing state it was never given.
    /// </remarks>
    Transitioned = 3,
}

/// <summary>
/// One thing that happened, as a plugin observes it.
/// </summary>
public sealed class EntityLifecycleContext
{
    /// <summary>One of <see cref="EntityKinds"/>, or a plugin's own namespaced kind.</summary>
    public required string EntityKind { get; init; }

    public required long EntityId { get; init; }

    /// <summary>
    /// The project the entity belongs to. Hooks are filtered by this, so an event never reaches a
    /// plugin the project has turned off.
    /// </summary>
    public required long ProjectId { get; init; }

    public required EntityLifecycleEvent Event { get; init; }

    /// <summary>
    /// For <see cref="EntityLifecycleEvent.Transitioned"/>, what it transitioned to, e.g.
    /// "completed" or "activated". Null for every other event.
    /// </summary>
    public string? Transition { get; init; }

    /// <summary>
    /// Display name of whoever caused it, matching the audit trail's attribution.
    /// </summary>
    public required string ActorName { get; init; }

    /// <summary>
    /// Whatever the raising service chose to include, e.g. a sprint's name. Strings only, because
    /// this is a notification rather than a data feed.
    /// </summary>
    /// <remarks>
    /// A hook that needs more should read it back through the SDK's data interfaces, where the
    /// capability checks apply. Handing over a rich object here would be a way around them.
    /// </remarks>
    public IReadOnlyDictionary<string, string?> Details { get; init; } =
        new Dictionary<string, string?>();
}

/// <summary>
/// Observes things happening across the application.
/// </summary>
/// <remarks>
/// The general form of <see cref="ICardLifecycleHook"/>, which stayed as the typed, card-specific
/// one because it can also WRITE: it returns plugin state that is merged onto the card. This
/// interface deliberately cannot. It is a notification, which is what makes it safe to raise from
/// anywhere without each call site having to reason about a plugin changing the outcome.
/// <para>
/// Until this existed, cards were the only thing a plugin could react to
/// (Specs/CodeQualityReview.md B1), which ruled out the most obvious integrations in a planning
/// tool: telling somebody a sprint closed, or that a test run failed.
/// </para>
/// <para>
/// <b>A hook must not assume it is the only one, and must not throw.</b> The caller catches and
/// logs, and one plugin's failure never fails the operation or stops another hook. Anything slow
/// belongs on a queue the hook owns, not in this call: these run inline with the request.
/// </para>
/// </remarks>
public interface IEntityLifecycleHook
{
    /// <summary>
    /// Stable identity of the contributing plugin, used for gating and log attribution. Match the
    /// plugin's assembly-derived key.
    /// </summary>
    string Key { get; }

    /// <summary>
    /// The kinds this hook cares about. An empty set means all of them.
    /// </summary>
    /// <remarks>
    /// Filtering here rather than inside the hook keeps an uninterested plugin off the request
    /// path entirely, which matters because these run inline.
    /// </remarks>
    IReadOnlySet<string> Kinds => new HashSet<string>();

    Task OnEntityEventAsync(EntityLifecycleContext context, CancellationToken ct);
}
