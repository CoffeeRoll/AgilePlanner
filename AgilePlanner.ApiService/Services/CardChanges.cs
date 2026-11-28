using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// The step every write to a card ends with: saving it, and what follows from its having changed.
/// </summary>
/// <remarks>
/// A card obeys a few rules that are not about any one field:
///
/// <list type="bullet">
/// <item>It is complete exactly while it is closed.</item>
/// <item>
/// It cannot be closed while its checklist has open items, when its type says so.
/// </item>
/// <item>Entering or leaving an active sprint is a change to that sprint's scope.</item>
/// <item>
/// A container closes when the last of its children does, and reopens when one of them does.
/// </item>
/// <item>
/// A plugin is told when a card is created, changed or removed: through the card's own hook, and
/// through the hook that observes every kind of thing.
/// </item>
/// </list>
///
/// A write does not choose which of these apply. It loads a card, changes it and hands it over
/// with what the card was before (<see cref="CardFacts"/>). What follows is worked out here, from
/// comparing the two, so a new way to change a card cannot leave a rule out.
/// </remarks>
public sealed class CardChanges(
    ICardRepository _cards,
    ISprintRepository _sprints,
    ISprintScopeEventRepository _scopeEvents,
    IChecklistRepository _checklists,
    ICardTypeCatalog _cardTypes,
    IEnumerable<ICardLifecycleHook> _hooks,
    PluginGate _gate,
    EntityLifecycle _lifecycle,
    IChangeOrigin _origin,
    ILogger<CardChanges> _logger)
{
    /// <summary>
    /// Keeps CompletedAt in lockstep with the state: stamped when the card enters "Closed"
    /// (preserved while it stays there), cleared when it leaves.
    /// </summary>
    public static void ApplyCompletion(Card card)
    {
        card.CompletedAt = card.State == WorkflowState.ClosedName
            ? card.CompletedAt ?? DateTime.UtcNow
            : null;
    }

    /// <summary>
    /// Saves a new card, giving it the next number in its project, and applies what follows from
    /// its arriving.
    /// </summary>
    public async Task AddAsync(Card card)
    {
        ApplyCompletion(card);
        await _cards.AddNumberedAsync(card.ProjectId, [card]);

        // Hooks are told once the card exists, since they are given its id and number. What one
        // returns is stored on the card, which takes a second save.
        if (await TellHooksAsync(CardLifecycleEvent.Created, card))
        {
            await _cards.UpdateAsync(card);
        }
        await RaiseAsync(EntityLifecycleEvent.Created, card, CardFacts.Absent);
        await FollowAsync(card, CardFacts.Absent, CardFacts.Of(card));
    }

    /// <summary>
    /// Saves a card that was changed, and applies what follows from the change.
    /// </summary>
    /// <param name="card">The card, already changed.</param>
    /// <param name="before">
    /// What it was before the change. <see cref="CardFacts.Absent"/> for a card coming back from
    /// the archive, which arrives as a new one would.
    /// </param>
    public async Task SaveAsync(Card card, CardFacts before)
    {
        if (await OpenChecklistItemsAsync(card, before) is { } open)
        {
            throw new ApiErrorException(CardErrors.ChecklistIncomplete(open.Open, open.Total));
        }
        ApplyCompletion(card);
        card.UpdatedAt = DateTime.UtcNow;

        // Before the save, so that what a hook returns is stored by it.
        await TellHooksAsync(CardLifecycleEvent.Updated, card);
        await _cards.UpdateAsync(card);
        await RaiseAsync(EntityLifecycleEvent.Updated, card, before);
        await FollowAsync(card, before, CardFacts.Of(card));
    }

    /// <summary>
    /// Applies what follows from a card having just been archived or removed outright.
    /// </summary>
    /// <param name="card">The card as it was.</param>
    /// <param name="before">What it was before it went.</param>
    public async Task RemovedAsync(Card card, CardFacts before)
    {
        await TellHooksAsync(CardLifecycleEvent.Deleted, card);
        await RaiseAsync(EntityLifecycleEvent.Deleted, card, before);
        await FollowAsync(card, before, CardFacts.Absent);
    }

    /// <summary>
    /// Records a card entering or leaving an ACTIVE sprint, which is what "scope change" means on
    /// the sprint report. A sprint that is not active records nothing: planning a future sprint is
    /// not a scope change, and neither is carrying unfinished work out of one that just completed.
    /// Title and points are copied, so the record survives later edits and deletes.
    /// </summary>
    public async Task RecordSprintScopeAsync(Card card, long? fromSprintId, long? toSprintId)
    {
        if (fromSprintId == toSprintId)
        {
            return;
        }
        if (fromSprintId is long from)
        {
            await AddEventAsync(from, added: false);
        }
        if (toSprintId is long to)
        {
            await AddEventAsync(to, added: true);
        }

        async Task AddEventAsync(long sprintId, bool added)
        {
            var sprint = await _sprints.GetByIdAsync(sprintId);
            if (sprint is null || !sprint.IsActive)
            {
                return;
            }
            await _scopeEvents.AddAsync(new SprintScopeEvent
            {
                SprintId = sprintId,
                CardId = card.Id,
                CardTitle = card.Title,
                StoryPoints = card.StoryPoints,
                Added = added,
                OccurredAt = DateTime.UtcNow,
            });
        }
    }

    /// <summary>
    /// The open items that stop this change, which closes the card, when its type requires the
    /// checklist done first. Null when nothing stops it.
    /// </summary>
    /// <remarks>
    /// Only the move into Closed is checked. A card that is already closed stays closed when an
    /// open item is added to it, and reopening is never stopped: the rule guards finishing, not
    /// being finished. A card coming back from the archive (<see cref="CardFacts.Absent"/>
    /// before) is not entering anything, so it is not checked either.
    /// </remarks>
    private async Task<(int Open, int Total)?> OpenChecklistItemsAsync(Card card, CardFacts before)
    {
        if (card.State != WorkflowState.ClosedName
            || before.State is null
            || before.State == WorkflowState.ClosedName
            || !(await _cardTypes.ResolveAsync(card.CardTypeId)).ChecklistBlocksClose)
        {
            return null;
        }
        var counts = (await _checklists.CountByCardsAsync([card.Id])).GetValueOrDefault(card.Id);
        var open = counts.Total - counts.Done;
        return open > 0 ? (open, counts.Total) : null;
    }

    /// <summary>
    /// What a saved change sets in motion, decided by comparing the card before and after.
    /// </summary>
    private async Task FollowAsync(Card card, CardFacts before, CardFacts after)
    {
        await RecordSprintScopeAsync(card, before.SprintId, after.SprintId);

        // A container follows its children. One whose child changed state, arrived or left may
        // now close or reopen. One the card stayed in, in the same state, has nothing new to
        // follow.
        var stateChanged = before.State != after.State;
        foreach (var container in after.Containers)
        {
            if (stateChanged || !before.Containers.Contains(container))
            {
                await RollUpAsync(container);
            }
        }
        foreach (var container in before.Containers.Except(after.Containers))
        {
            await RollUpAsync(container);
        }
    }

    /// <summary>
    /// Completion rollup: a container type closes when ALL its children are closed, and reopens
    /// when any child reopens. Answers "all the epic's work is done but the
    /// epic did nothing". Only types flagged <c>RollUpCompletion</c> auto-close; an empty
    /// container never does.
    /// </summary>
    private async Task RollUpAsync(long containerId)
    {
        var container = await _cards.GetByIdAsync(containerId);
        if (container is null || !await _cardTypes.RollsUpCompletionAsync(container.CardTypeId))
        {
            return;
        }

        // Everything under it, in any project, except markers: a marker notes a date in a
        // container's work and is not part of it.
        var children = new List<Card>();
        foreach (var child in await _cards.GetByParentAsync(container.Id))
        {
            if (!await _cardTypes.IsMarkerAsync(child.CardTypeId))
            {
                children.Add(child);
            }
        }
        if (children.Count == 0)
        {
            return;
        }

        var state = CardRollup.ResolveState(children.Select(c => c.State).ToList(), container.State);
        if (state is null)
        {
            return; // already in the right state
        }

        // A container whose own checklist must be done first stays open. The child that finished
        // has done nothing wrong, so its save is not refused for the container's list.
        var before = CardFacts.Of(container);
        container.State = state;
        if (await OpenChecklistItemsAsync(container, before) is not null)
        {
            container.State = before.State!;
            return;
        }

        // The container changes as any card does, so the same things follow: plugins are told,
        // and its own container may close or reopen in turn (an epic closing can complete its
        // program epic).
        await SaveAsync(container, before);
    }

    /// <summary>
    /// Raises the change through the mechanism that covers every kind of thing, for a plugin
    /// that observes them all through one hook rather than cards through their own.
    /// </summary>
    /// <remarks>
    /// The details say which card and what state it is in, and what state it was in when the
    /// change moved it. A hook that needs more reads the card: it is saved by now.
    /// </remarks>
    private Task RaiseAsync(EntityLifecycleEvent lifecycleEvent, Card card, CardFacts before)
    {
        var details = new Dictionary<string, string?>
        {
            ["number"] = card.Number.ToString(CultureInfo.InvariantCulture),
            ["title"] = card.Title,
            ["state"] = card.State,
        };
        if (lifecycleEvent == EntityLifecycleEvent.Updated && before.State is not null && before.State != card.State)
        {
            details["previousState"] = before.State;
        }
        return _lifecycle.RaiseAsync(
            EntityKinds.Card, card.Id, card.ProjectId, lifecycleEvent,
            actorName: _origin.UserName ?? _origin.PluginName ?? "system",
            details: details);
    }

    private static CardSnapshot Snapshot(Card card) => new()
    {
        Id = card.Id,
        ProjectId = card.ProjectId,
        Number = card.Number,
        Title = card.Title,
        Type = (int)card.CardTypeId,
        State = card.State,
        AssignedUserId = card.AssignedUserId,
        CompletedAt = card.CompletedAt,
    };

    /// <summary>
    /// Tells each plugin hook that is enabled for the card's project. A failing hook is logged
    /// and skipped: a plugin never breaks a card operation. Returns true when a hook returned
    /// data, which is now in the card's plugin state for the caller to save (ignored for a
    /// removed card).
    /// </summary>
    private async Task<bool> TellHooksAsync(CardLifecycleEvent lifecycleEvent, Card card)
    {
        var wroteData = false;
        foreach (var hook in _hooks)
        {
            if (!_gate.IsEnabledForProject(hook, card.ProjectId))
            {
                continue;
            }
            try
            {
                var data = await hook.OnCardEventAsync(lifecycleEvent, Snapshot(card), CancellationToken.None);
                if (data is { Count: > 0 } && lifecycleEvent != CardLifecycleEvent.Deleted)
                {
                    card.PluginState = PluginStateWriter.Merge(card.PluginState, hook.Key, data);
                    wroteData = true;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Card lifecycle hook {Hook} failed for card {CardId} ({Event})",
                    hook.Key, card.Id, lifecycleEvent);
            }
        }
        return wroteData;
    }
}
