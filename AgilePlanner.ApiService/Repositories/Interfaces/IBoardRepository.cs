using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface IBoardRepository : IRepository<Board>
    {
        Task<IReadOnlyList<Board>> GetByProjectAsync(long projectId);
        Task<Board?> GetBySprintAsync(long sprintId);
    }
}