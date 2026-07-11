using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Per-request memo of the full project table, keyed by id — parent-chain resolution
/// (archive-delete inheritance, cycle checks) needs the whole graph, and several code paths
/// used to each load it separately within one request. Scoped, so it can never go stale
/// across requests; within a request the entries are the DbContext's tracked instances, so
/// same-request mutations stay visible.
/// </summary>
public class ProjectGraphCache(IProjectRepository _projects)
{
    private Task<Dictionary<long, Project>>? _all;

    public Task<Dictionary<long, Project>> GetAsync() => _all ??= LoadAsync();

    private async Task<Dictionary<long, Project>> LoadAsync()
        => (await _projects.GetAllAsync()).ToDictionary(p => p.Id);
}
