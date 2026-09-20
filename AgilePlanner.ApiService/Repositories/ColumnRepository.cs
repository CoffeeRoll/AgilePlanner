using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class ColumnRepository(ApplicationDbContext context)
        : HardDeleteRepositoryBase<BoardColumn>(context), IColumnRepository
    {
        /// <summary>
        /// A board's columns in the order they are drawn.
        /// </summary>
        /// <remarks>
        /// Position order is not a display detail the caller can re-apply: it IS the board's
        /// left-to-right layout, and every consumer wants the same one.
        /// </remarks>
        public async Task<IReadOnlyList<BoardColumn>> GetByBoardAsync(long boardId)
        {
            return await _dbSet
                .Where(c => c.BoardId == boardId)
                .OrderBy(c => c.Position)
                .ToListAsync();
        }
    }
}
