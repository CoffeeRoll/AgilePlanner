using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class ProjectRepository(ApplicationDbContext context) : RepositoryBase<Project>(context), IProjectRepository
    {
        public async Task<IReadOnlyList<Project>> GetByIdsAsync(IReadOnlyCollection<long> ids)
        {
            if (ids.Count == 0)
            {
                return [];
            }
            return await _dbSet
                .Where(p => !p.IsDeleted && ids.Contains(p.Id))
                .ToListAsync();
        }
    }
}
