using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class SprintRepository(ApplicationDbContext context) : RepositoryBase<Sprint>(context), ISprintRepository
    {
        public async Task<IReadOnlyList<Sprint>> GetByProjectAsync(long projectId)
        {
            return await _dbSet
                .Where(s => !s.IsDeleted && s.ProjectId == projectId)
                .OrderByDescending(s => s.IsActive)
                .ThenByDescending(s => s.StartDate)
                .ToListAsync();
        }

        public async Task<IReadOnlyList<Sprint>> GetByProjectIdsAsync(IReadOnlyCollection<long> projectIds)
        {
            return await _dbSet
                .Where(s => !s.IsDeleted && projectIds.Contains(s.ProjectId))
                .ToListAsync();
        }

        public async Task<Sprint?> GetActiveByProjectAsync(long projectId)
        {
            return await _dbSet
                .FirstOrDefaultAsync(s => !s.IsDeleted && s.ProjectId == projectId && s.IsActive);
        }

    }
}
