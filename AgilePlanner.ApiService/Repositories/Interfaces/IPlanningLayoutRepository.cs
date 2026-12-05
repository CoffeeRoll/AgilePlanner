using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces;

/// <summary>
/// Saved planning-page layouts, each with its columns.
/// </summary>
public interface IPlanningLayoutRepository
{
    /// <summary>
    /// The layout with its columns, tracked so a change can be saved; null when there is none.
    /// </summary>
    Task<PlanningLayout?> GetAsync(long id);

    /// <summary>
    /// A user's personal layouts and the ones shared with a project, with their columns.
    /// </summary>
    Task<IReadOnlyList<PlanningLayout>> GetVisibleAsync(Guid userId, long projectId);

    Task<int> CountPersonalAsync(Guid userId);

    Task<int> CountSharedAsync(long projectId);

    Task<PlanningLayout> AddAsync(PlanningLayout layout);

    /// <summary>
    /// Saves changes made to a layout got from <see cref="GetAsync"/>.
    /// </summary>
    Task SaveAsync();

    Task DeleteAsync(PlanningLayout layout);
}
