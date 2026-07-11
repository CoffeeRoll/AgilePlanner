using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface ISprintRepository : IRepository<Sprint>
    {
        Task<Sprint?> GetActiveByProjectAsync(long projectId);
        Task<IReadOnlyList<Sprint>> GetByProjectAsync(long projectId);
    }
}