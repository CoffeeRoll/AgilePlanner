using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    /// <summary>
    /// Requirements. Soft-deleted, so that REQ numbers are never reused.
    /// </summary>
    public class RequirementRepository(ApplicationDbContext context)
        : RepositoryBase<Requirement>(context), IRequirementRepository
    {
        /// <summary>By the per-project number shown to users ("REQ-12"), not the database id.</summary>
        public Task<Requirement?> GetByNumberAsync(long projectId, int number)
            => _dbSet.FirstOrDefaultAsync(r => r.ProjectId == projectId && r.Number == number && !r.IsDeleted);

        public async Task<IReadOnlyList<Requirement>> GetByProjectAsync(long projectId)
        {
            return await _dbSet
                .Where(r => r.ProjectId == projectId && !r.IsDeleted)
                .OrderBy(r => r.Number)
                .ToListAsync();
        }

        /// <summary>
        /// Includes soft-deleted rows so numbers are never reused.
        /// </summary>
        public async Task<int> GetMaxNumberAsync(long projectId)
        {
            return await _dbSet
                .Where(r => r.ProjectId == projectId)
                .Select(r => (int?)r.Number)
                .MaxAsync() ?? 0;
        }

        public Task AddNumberedAsync(Requirement requirement) => NumberedInsert.SaveAsync(
            _context, [requirement], () => GetMaxNumberAsync(requirement.ProjectId), ApplicationDbContext.RequirementNumberIndex);
    }
}
