using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface IColumnRepository
    {
        Task<BoardColumn> AddAsync(BoardColumn entity);
        Task<bool> DeleteAsync(long id);
        Task<IReadOnlyList<BoardColumn>> GetByBoardAsync(long boardId);
        Task<BoardColumn?> GetByIdAsync(long id);
        Task<BoardColumn> UpdateAsync(BoardColumn entity);
    }
}