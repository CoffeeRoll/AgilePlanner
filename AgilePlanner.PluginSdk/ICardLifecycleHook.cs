using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// What happened to the card.
/// </summary>
public enum CardLifecycleEvent
{
    Created = 0,
    Updated = 1,
    Deleted = 2,
}

/// <summary>
/// A point-in-time view of a card, handed to lifecycle hooks. Deliberately a plain
/// snapshot (not the tracked entity) so hooks can't mutate core fields.
/// </summary>
public sealed class CardSnapshot
{
    public required long Id { get; init; }
    public required long ProjectId { get; init; }

    /// <summary>
    /// Per-project sequence number (refs like "AGP-42").
    /// </summary>
    public required int Number { get; init; }

    public required string Title { get; init; }

    /// <summary>
    /// Work item type: 0=Task, 1=Bug, 2=Story, 3=Epic, 4=Feature.
    /// </summary>
    public required int Type { get; init; }

    /// <summary>
    /// Workflow state name ("New" ... "Closed").
    /// </summary>
    public required string State { get; init; }

    public Guid? AssignedUserId { get; init; }
    public DateTime? CompletedAt { get; init; }
}

/// <summary>
/// Optional plugin capability: react to work items being created, updated, or deleted. The
/// host tells every registered hook (filtered per project through the plugin gate). A hook
/// may return data to persist: it is merged into the card's plugin state under the hook's
/// <see cref="Key"/> (ignored for <see cref="CardLifecycleEvent.Deleted"/>). Hooks must be
/// fast and MUST NOT throw for expected failures - a throwing hook is logged and skipped,
/// never failing the operation.
/// </summary>
/// <remarks>
/// <para>
/// When each event is raised:
/// </para>
/// <list type="bullet">
/// <item>
/// <see cref="CardLifecycleEvent.Created"/>: a card was made through the API or by a plugin.
/// Raised once the card exists, so the snapshot carries its id and number.
/// </item>
/// <item>
/// <see cref="CardLifecycleEvent.Updated"/>: any later write to the card, whichever screen or
/// call made it: the editor's save, a board drag, a reorder, a change of state, flags, dates,
/// assignee, sprint, epic or parent, and coming back from the archive. A container that closes
/// or reopens because of its children is itself updated, and raises this too. Raised just
/// before the save, so that what the hook returns is stored by it; the snapshot is the card
/// as it is about to be saved.
/// </item>
/// <item>
/// <see cref="CardLifecycleEvent.Deleted"/>: the card was archived or removed, as was each of
/// its subtasks. Raised after it has gone.
/// </item>
/// </list>
/// <para>
/// Two bulk paths raise nothing: a file import, which carries the plugin's own stored data
/// with it, and a completed sprint handing its unfinished cards back to the backlog.
/// </para>
/// </remarks>
public interface ICardLifecycleHook
{
    /// <summary>
    /// Stable key, conventionally matching the plugin ("myplugin"). Namespaces any
    /// returned data in the card's plugin state.
    /// </summary>
    string Key { get; }

    /// <summary>
    /// Handles one lifecycle event. Return data to merge into the card's plugin
    /// state under <see cref="Key"/> (values must be JSON-serializable), or null for none.
    /// </summary>
    Task<IReadOnlyDictionary<string, object?>?> OnCardEventAsync(
        CardLifecycleEvent lifecycleEvent, CardSnapshot card, CancellationToken ct);
}
