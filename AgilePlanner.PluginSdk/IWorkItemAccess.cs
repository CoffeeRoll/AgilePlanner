using AgilePlanner.Dtos.Planner;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// Host-implemented, READ-ONLY access to work items for plugins whose feature references them
/// (e.g. an estimation ceremony pointing a card). Always project-scoped: a plugin passes the
/// project it has already authorized the caller for, and the host returns the item only if it
/// actually belongs there - so a crafted request can never reach across projects.
/// </summary>
/// <remarks>
/// Returns the app's canonical work-item wire shape (<see cref="CardDto"/> from
/// <c>AgilePlanner.Dtos</c>, the contract assembly both core and plugins already share for the
/// graph DTOs) rather than a trimmed summary: consumers typically hand the item straight to the
/// shared card UI, which needs the whole shape. A narrower projection would just force every
/// caller to re-fetch the rest.
/// </remarks>
[Obsolete("Superseded by IPluginData<TPlugin>: data.AsUser(User).WorkItems.GetAsync(cardId, ct). " +
    "This seam trusts the CALLING plugin to have authorized the project it passes; the data API " +
    "resolves the item's owning project and checks for itself. See Specs/PluginDataAccess.md.")]
public interface IWorkItemAccess
{
    /// <summary>
    /// The work item, or null when it doesn't exist or isn't in
    /// <paramref name="projectId"/> (which makes this the membership-safe existence check too).
    /// </summary>
    Task<CardDto?> GetAsync(long projectId, long cardId, CancellationToken ct);
}

/// <summary>
/// Host-implemented, NARROW estimate write - deliberately the only mutation of core work items
/// exposed to plugins. Scoped to the story-points field so a plugin can never touch anything else
/// on a card, and project-scoped for the same reason as <see cref="IWorkItemAccess"/>.
/// </summary>
[Obsolete("Superseded by IPluginData<TPlugin>: data.AsUser(User).WorkItems.SetStoryPointsAsync(cardId, points, ct). " +
    "The data API caps the write at the acting user's own rights, requires a granted capability, " +
    "and records the plugin in the audit trail. See Specs/PluginDataAccess.md.")]
public interface IEstimateWriter
{
    /// <summary>
    /// Sets the work item's story points (clamped to >= 0), touching no other field.
    /// False when the item doesn't exist or isn't in <paramref name="projectId"/>.
    /// </summary>
    Task<bool> SetStoryPointsAsync(long projectId, long cardId, int points, string actor, CancellationToken ct);
}

/// <summary>
/// A user's display identity, as plugins may see it.
/// </summary>
/// <remarks>
/// Presentation only - deliberately NO email, role, or account state. A plugin that
/// legitimately needs emails gets them from the client, which already holds them (the pattern the
/// member-contacts flow uses).
/// </remarks>
public sealed record UserSummary(Guid Id, string DisplayName, string? ProfileImageUrl);

/// <summary>
/// Host-implemented lookup turning user ids a plugin already holds (e.g. the authors of its own
/// rows) into display identity, so plugin UIs can show names and avatars without a core reference.
/// </summary>
public interface IUserDirectory
{
    /// <summary>
    /// Display identity for the given users, keyed by id. Unknown ids are simply absent.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, UserSummary>> GetAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken ct);
}
