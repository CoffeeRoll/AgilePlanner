using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface ISwimlaneRepository
    {
        Task<Swimlane> AddAsync(Swimlane entity);
        Task<bool> DeleteAsync(long id);
        Task<IReadOnlyList<Swimlane>> GetByBoardAsync(long boardId);
        Task<Swimlane?> GetByIdAsync(long id);
        Task<Swimlane> UpdateAsync(Swimlane entity);
    }
}