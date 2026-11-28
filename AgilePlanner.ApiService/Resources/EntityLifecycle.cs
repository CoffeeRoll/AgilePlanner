using AgilePlanner.ApiService.LiveNotices;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Raises <see cref="IEntityLifecycleHook"/> events, with the gating and failure isolation every
/// call site would otherwise have to remember.
/// </summary>
/// <remarks>
/// A service raising an event should not have to know that hooks are filtered by project, that a
/// hook may declare the kinds it wants, or that a throwing plugin must not fail the operation that
/// triggered it. Putting that here means adding an event to a new service is one line, which is
/// the difference between "we could raise events elsewhere" and events actually appearing.
/// <para>
/// This is the inline version, which is honest about what it is: hooks run on the request thread,
/// so a slow plugin slows the request. The interface says so and tells plugins to queue. Moving to
/// a real out-of-band dispatch is a change here and nowhere else.
/// </para>
/// </remarks>
public sealed class EntityLifecycle(
    IEnumerable<IEntityLifecycleHook> _hooks,
    PluginGate _gate,
    LiveNoticeBuffer _notices,
    ILogger<EntityLifecycle> _logger)
{
    /// <summary>
    /// Tells every interested, enabled plugin that something happened. Never throws.
    /// </summary>
    public async Task RaiseAsync(EntityLifecycleContext context, CancellationToken ct = default)
    {
        Notify(context);
        foreach (var hook in _hooks)
        {
            // An empty set means "every kind", so an uninterested hook is skipped before it costs
            // anything.
            if (hook.Kinds.Count > 0 && !hook.Kinds.Contains(context.EntityKind))
            {
                continue;
            }
            if (!_gate.IsEnabledForProject(hook, context.ProjectId))
            {
                continue;
            }
            try
            {
                await hook.OnEntityEventAsync(context, ct);
            }
            catch (Exception ex)
            {
                // Swallowed on purpose. The sprint DID complete; a plugin that could not be told
                // about it is not a reason to fail the request or to skip the next plugin.
                _logger.LogWarning(
                    ex,
                    "Entity lifecycle hook {Hook} failed for {Kind} {Id} ({Event}{Transition})",
                    hook.Key, context.EntityKind, context.EntityId, context.Event,
                    context.Transition is null ? "" : ":" + context.Transition);
            }
        }
    }

    /// <summary>
    /// Tells the pages open on the project that a card or sprint changed (Specs/SSE.md). Held
    /// until the request succeeds, so it costs nothing if the change is rolled back.
    /// </summary>
    private void Notify(EntityLifecycleContext context)
    {
        var kind = context.EntityKind switch
        {
            EntityKinds.Card => LiveNoticeKinds.Card,
            EntityKinds.Sprint => LiveNoticeKinds.Sprint,
            _ => null,
        };
        if (kind is null)
        {
            return;
        }
        _notices.Add(context.ProjectId, new LiveNotice
        {
            Kind = kind,
            Id = context.EntityId.ToString(CultureInfo.InvariantCulture),
            Action = context.Transition ?? context.Event.ToString().ToLowerInvariant(),
        });
    }

    /// <summary>
    /// Convenience for the common shape: a kind, an id, a project and an event.
    /// </summary>
    public Task RaiseAsync(
        string entityKind,
        long entityId,
        long projectId,
        EntityLifecycleEvent lifecycleEvent,
        string actorName,
        string? transition = null,
        IReadOnlyDictionary<string, string?>? details = null,
        CancellationToken ct = default) =>
        RaiseAsync(
            new EntityLifecycleContext
            {
                EntityKind = entityKind,
                EntityId = entityId,
                ProjectId = projectId,
                Event = lifecycleEvent,
                ActorName = actorName,
                Transition = transition,
                Details = details ?? new Dictionary<string, string?>(),
            },
            ct);
}
