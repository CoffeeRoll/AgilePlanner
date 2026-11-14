using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface IRequirementRepository
    {
        Task<Requirement?> GetByIdAsync(long id);
        Task<Requirement?> GetByNumberAsync(long projectId, int number);
        Task<IReadOnlyList<Requirement>> GetByProjectAsync(long projectId);
        /// <summary>
        /// Saves a new requirement, giving it the next number in its project.
        /// </summary>
        Task AddNumberedAsync(Requirement requirement);
        Task<Requirement> UpdateAsync(Requirement requirement);
        Task<bool> DeleteAsync(long id);
    }
}
