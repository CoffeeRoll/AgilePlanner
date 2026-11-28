using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// The days the open cards under each container fall on, at any depth: where a container's work
/// is actually scheduled, whatever its own dates say (Specs/PlanningLayouts.md, "Dates roll up").
/// Pure, so it can be tested without a database.
/// </summary>
public static class ContainerSpans
{
    /// <summary>
    /// The span under each container that has dated, open cards under it, keyed by the container.
    /// </summary>
    /// <param name="cards">Live cards, each with the kind of its type.</param>
    /// <remarks>
    /// A card counts with its own dates, and one date alone counts as that day. Containers count
    /// as well as work, since a feature's dates are part of its epic's plan. Markers and closed
    /// cards do not count: the span is where the work still to do falls. A chain that loops, which
    /// the rules never allow, is followed once round and no further.
    /// </remarks>
    public static Dictionary<long, DateSpan> Of(IReadOnlyList<(Card Card, CardTypeKind Kind)> cards)
    {
        var byId = new Dictionary<long, Card>();
        foreach (var (card, _) in cards)
        {
            byId[card.Id] = card;
        }

        var spans = new Dictionary<long, DateSpan>();
        foreach (var (card, kind) in cards)
        {
            if (kind == CardTypeKind.Marker || card.CompletedAt != null || OwnSpan(card) is not DateSpan own)
            {
                continue;
            }
            var seen = new HashSet<long>();
            for (var parentId = card.ParentId;
                 parentId is long id && byId.TryGetValue(id, out var parent) && seen.Add(id);
                 parentId = parent.ParentId)
            {
                spans[id] = spans.TryGetValue(id, out var span) ? span.Join(own) : own;
            }
        }
        return spans;
    }

    private static DateSpan? OwnSpan(Card card)
    {
        var start = card.StartDate ?? card.DueDate;
        var due = card.DueDate ?? card.StartDate;
        return start is { } s && due is { } d ? new DateSpan(s.Date, d.Date) : null;
    }
}
