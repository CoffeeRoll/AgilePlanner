using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface IPipelineRepository
    {
        Task<Pipeline?> GetByIdAsync(long id);
        Task<Pipeline?> GetByNumberAsync(long projectId, int number);
        Task<IReadOnlyList<Pipeline>> GetByProjectAsync(long projectId);
        Task<int> GetMaxNumberAsync(long projectId);
        Task<Pipeline> AddAsync(Pipeline pipeline);
        Task<Pipeline> UpdateAsync(Pipeline pipeline);
        Task<bool> DeleteAsync(long id);
    }
}
