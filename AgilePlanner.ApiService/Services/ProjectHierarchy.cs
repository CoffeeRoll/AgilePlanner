using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;

namespace AgilePlanner.ApiService.Services;

/// <summary>Parent/child project chain helpers (cycle-safe).</summary>
public static class ProjectHierarchy
{
    /// <summary>The project plus its ancestors, nearest first. Stops on cycles.</summary>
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

    /// <summary>First explicit ArchiveDeletedCards setting up the chain; default is archive (true).</summary>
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

    /// <summary>True when making <paramref name="parentId"/> the parent of
    /// <paramref name="projectId"/> would create a cycle.</summary>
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
