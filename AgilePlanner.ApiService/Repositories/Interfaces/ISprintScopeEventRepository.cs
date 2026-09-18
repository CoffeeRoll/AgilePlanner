using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface ISprintScopeEventRepository
    {
        Task AddAsync(SprintScopeEvent scopeEvent);
        /// <summary>
        /// All scope changes for a sprint, oldest first.
        /// </summary>
        Task<IReadOnlyList<SprintScopeEvent>> GetBySprintAsync(long sprintId);
    }
}
