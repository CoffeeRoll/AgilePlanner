using AgilePlanner.Dtos.Planner;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces;

public interface IDependencyGraphService
{
    /// <summary>
    /// The graph of one scope: "card" (with a depth), "sprint", "container", "backlog" or "all". Throws
    /// an <see cref="Errors.ApiErrorException"/> for an unknown scope (400) or one not in the
    /// project (404). <paramref name="canAccessProject"/> decides which other projects' cards can
    /// be shown.
    /// </summary>
    Task<DependencyGraphDto> GetAsync(long projectId, string? scope, long? id, int? depth, Func<long, Task<bool>> canAccessProject);

    /// <summary>
    /// Problem counts for each of the project's active and planned sprints.
    /// </summary>
    Task<IReadOnlyList<DependencyProblemCountDto>> GetProblemCountsAsync(long projectId, Func<long, Task<bool>> canAccessProject);
}
