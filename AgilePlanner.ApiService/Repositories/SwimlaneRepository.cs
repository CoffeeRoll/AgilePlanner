using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class SwimlaneRepository(ApplicationDbContext context)
        : HardDeleteRepositoryBase<Swimlane>(context), ISwimlaneRepository
    {
        /// <summary>
        /// A board's swimlanes in the order they are drawn, top to bottom.
        /// </summary>
        public async Task<IReadOnlyList<Swimlane>> GetByBoardAsync(long boardId)
        {
            return await _dbSet
                .Where(s => s.BoardId == boardId)
                .OrderBy(s => s.Position)
                .ToListAsync();
        }
    }
}
