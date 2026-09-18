using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Parent/child project chain helpers (cycle-safe).
/// </summary>
public static class ProjectHierarchy
{
    /// <summary>
    /// The project plus its ancestors, nearest first. Stops on cycles.
    /// </summary>
    public static List<long> AncestorChain(long projectId, IReadOnlyDictionary<long, Project> all)
    {
        var chain = new List<long>();
        var visited = new HashSet<long>();
        long? current = projectId;
        while (current.HasValue && visited.Add(current.Value) && all.TryGetValue(current.Value, out var p))
        {
            chain.Add(p.Id);
            current = p.ParentProjectId;
        }
        return chain;
    }

    /// <summary>
    /// First explicit ArchiveDeletedCards setting up the chain; default is archive (true).
    /// </summary>
    public static bool ResolveArchiveDeletedCards(long projectId, IReadOnlyDictionary<long, Project> all)
    {
        var visited = new HashSet<long>();
        long? current = projectId;
        while (current.HasValue && visited.Add(current.Value) && all.TryGetValue(current.Value, out var p))
        {
            if (p.ArchiveDeletedCards.HasValue)
            {
                return p.ArchiveDeletedCards.Value;
            }
            current = p.ParentProjectId;
        }
        return true;
    }

    /// <summary>
    /// First explicit ConfirmDirectClose setting up the chain; default is ASK (true).
    /// </summary>
    /// <remarks>
    /// Default on because closing stamps CompletedAt - which drives burndown, velocity and
    /// epic roll-up - and reopening clears it, so a mis-click is not cleanly reversible. The people
    /// who find the prompt annoying are the ones who will find the setting.
    /// </remarks>
    public static bool ResolveConfirmDirectClose(long projectId, IReadOnlyDictionary<long, Project> all)
    {
        var visited = new HashSet<long>();
        long? current = projectId;
        while (current.HasValue && visited.Add(current.Value) && all.TryGetValue(current.Value, out var p))
        {
            if (p.ConfirmDirectClose.HasValue)
            {
                return p.ConfirmDirectClose.Value;
            }
            current = p.ParentProjectId;
        }
        return true;
    }

    /// <summary>
    /// The project plus every descendant, breadth-first (cycle-safe). Used for
    /// program rollups, where a program's scope is its whole subtree.
    /// </summary>
    public static List<long> SubtreeIds(long rootId, IReadOnlyDictionary<long, Project> all)
    {
        var childrenOf = new Dictionary<long, List<long>>();
        foreach (var p in all.Values)
        {
            if (p.ParentProjectId is long parentId)
            {
                if (!childrenOf.TryGetValue(parentId, out var list))
                {
                    childrenOf[parentId] = list = new List<long>();
                }
                list.Add(p.Id);
            }
        }

        var result = new List<long>();
        var visited = new HashSet<long>();
        var queue = new Queue<long>();
        queue.Enqueue(rootId);
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            if (!visited.Add(id))
            {
                continue;
            }
            result.Add(id);
            if (childrenOf.TryGetValue(id, out var children))
            {
                foreach (var child in children)
                {
                    queue.Enqueue(child);
                }
            }
        }
        return result;
    }

    /// <summary>
    /// True when making <paramref name="parentId"/> the parent of
    /// <paramref name="projectId"/> would create a cycle.
    /// </summary>
    public static bool WouldCreateCycle(long projectId, long parentId, IReadOnlyDictionary<long, Project> all)
    {
        var visited = new HashSet<long>();
        long? current = parentId;
        while (current.HasValue && visited.Add(current.Value))
        {
            if (current.Value == projectId)
            {
                return true;
            }
            current = all.TryGetValue(current.Value, out var p) ? p.ParentProjectId : null;
        }
        return false;
    }
}
