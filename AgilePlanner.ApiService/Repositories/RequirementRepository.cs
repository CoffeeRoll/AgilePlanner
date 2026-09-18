using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class RequirementRepository(ApplicationDbContext context) : IRequirementRepository
    {
        private readonly ApplicationDbContext _context = context;
        private readonly DbSet<Requirement> _dbSet = context.Set<Requirement>();

        public Task<Requirement?> GetByIdAsync(long id)
            => _dbSet.FirstOrDefaultAsync(r => r.Id == id && !r.IsDeleted);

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

        public async Task<Requirement> AddAsync(Requirement requirement)
        {
            var added = await _dbSet.AddAsync(requirement);
            await _context.SaveChangesAsync();
            return added.Entity;
        }

        public async Task<Requirement> UpdateAsync(Requirement requirement)
        {
            _dbSet.Update(requirement);
            await _context.SaveChangesAsync();
            return requirement;
        }

        public async Task<bool> DeleteAsync(long id)
        {
            var requirement = await GetByIdAsync(id);
            if (requirement is null)
            {
                return false;
            }
            requirement.IsDeleted = true;
            return await _context.SaveChangesAsync() > 0;
        }
    }
}
