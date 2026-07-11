using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class BoardRepository(ApplicationDbContext context) : RepositoryBase<Board>(context), IBoardRepository
    {
        public async Task<IReadOnlyList<Board>> GetByProjectAsync(long projectId)
        {
            return await _dbSet
                .Where(b => !b.IsDeleted && b.ProjectId == projectId)
                .ToListAsync();
        }

        public async Task<Board?> GetBySprintAsync(long sprintId)
        {
            return await _dbSet.FirstOrDefaultAsync(b => !b.IsDeleted && b.SprintId == sprintId);
        }
    }
}
