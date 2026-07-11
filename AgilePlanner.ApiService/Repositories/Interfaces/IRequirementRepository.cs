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
        Task<int> GetMaxNumberAsync(long projectId);
        Task<Requirement> AddAsync(Requirement requirement);
        Task<Requirement> UpdateAsync(Requirement requirement);
        Task<bool> DeleteAsync(long id);
    }
}
