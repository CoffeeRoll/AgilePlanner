using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// How much work sits under each container, at any depth: an epic counts the stories in its
/// features as well as the ones put straight in it (Specs/CardHierarchy.md, "Views"). Pure, so it
/// can be tested without a database.
/// </summary>
public static class ContainerProgress
{
    /// <summary>
    /// The work under each container of a project, keyed by the container's id, and the work
    /// under none at key 0.
    /// </summary>
    /// <param name="cards">The project's live cards, each with the kind of its type.</param>
    /// <remarks>
    /// Only work counts: a container's own estimate is a rough size, and counting it as well as the
    /// work inside would count the same thing twice. Work whose parent is not among the cards (it
    /// was archived) counts as under none, as its parent is gone. A chain that loops, which the
    /// rules never allow, is followed once round and no further.
    /// </remarks>
    public static Dictionary<long, ContainerCounts> Of(IReadOnlyList<(Card Card, CardTypeKind Kind)> cards)
    {
        var byId = new Dictionary<long, Card>();
        foreach (var (card, _) in cards)
        {
            byId[card.Id] = card;
        }

        var counts = new Dictionary<long, ContainerCounts>();
        void Add(long key, Card work)
        {
            var done = work.CompletedAt != null;
            var points = work.StoryPoints ?? 0;
            var c = counts.GetValueOrDefault(key, ContainerCounts.Empty);
            counts[key] = new ContainerCounts(
                c.ItemCount + 1,
                c.DoneItemCount + (done ? 1 : 0),
                c.TotalPoints + points,
                c.DonePoints + (done ? points : 0));
        }

        foreach (var (card, kind) in cards)
        {
            if (kind != CardTypeKind.WorkItem)
            {
                continue;
            }
            var seen = new HashSet<long>();
            var under = false;
            for (var parentId = card.ParentId;
                 parentId is long id && byId.TryGetValue(id, out var parent) && seen.Add(id);
                 parentId = parent.ParentId)
            {
                Add(id, card);
                under = true;
            }
            if (!under)
            {
                Add(0, card);
            }
        }
        return counts;
    }
}
