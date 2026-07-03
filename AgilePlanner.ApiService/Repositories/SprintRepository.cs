using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class SprintRepository(ApplicationDbContext context) : RepositoryBase<Sprint>(context)
    {
        public async Task<IReadOnlyList<Sprint>> GetByProjectAsync(long projectId)
        {
            return await _dbSet
                .Where(s => !s.IsDeleted && s.ProjectId == projectId)
                .OrderByDescending(s => s.IsActive)
                .ThenByDescending(s => s.StartDate)
                .ToListAsync();
        }

        public async Task<Sprint?> GetActiveByProjectAsync(long projectId)
        {
            return await _dbSet
                .FirstOrDefaultAsync(s => !s.IsDeleted && s.ProjectId == projectId && s.IsActive);
        }

        /// <summary>Clears the active flag on every sprint in a project (used when activating a new one).</summary>
        public async Task DeactivateAllAsync(long projectId)
        {
            var active = await _dbSet
                .Where(s => !s.IsDeleted && s.ProjectId == projectId && s.IsActive)
                .ToListAsync();
            foreach (var s in active)
            {
                s.IsActive = false;
                if (s.Status == SprintStatus.Active)
                {
                    s.Status = SprintStatus.Completed;
                }
            }
            await _context.SaveChangesAsync();
        }
    }
}
