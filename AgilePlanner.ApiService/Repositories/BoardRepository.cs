using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class BoardRepository(ApplicationDbContext context) : RepositoryBase<Board>(context)
    {
        public async Task<IReadOnlyList<Board>> GetByProjectAsync(long projectId)
        {
            return await _dbSet
                .Where(b => !b.IsDeleted && b.ProjectId == projectId)
                .ToListAsync();
        }
    }
}
