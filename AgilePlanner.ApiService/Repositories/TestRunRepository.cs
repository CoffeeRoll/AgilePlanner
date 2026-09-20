using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class TestRunRepository(ApplicationDbContext context) : ITestRunRepository
    {
        private readonly ApplicationDbContext _context = context;
        private readonly DbSet<TestRun> _dbSet = context.Set<TestRun>();

        public Task<TestRun?> GetByIdAsync(long id, bool includeSteps = false)
        {
            var query = _dbSet.AsQueryable();
            if (includeSteps)
            {
                query = query.Include(r => r.Steps.OrderBy(s => s.Position));
            }
            return query.FirstOrDefaultAsync(r => r.Id == id && !r.IsDeleted);
        }

        public Task<TestRun?> GetByNumberAsync(long projectId, int number)
            => _dbSet.FirstOrDefaultAsync(r => r.ProjectId == projectId && r.Number == number && !r.IsDeleted);

        public async Task<IReadOnlyList<TestRun>> GetByPlanAsync(long testPlanId)
        {
            return await _dbSet
                .Where(r => r.TestPlanId == testPlanId && !r.IsDeleted)
                .OrderByDescending(r => r.Number)
                .ToListAsync();
        }

        public async Task<IReadOnlyList<TestRun>> GetByProjectAsync(long projectId)
        {
            return await _dbSet
                .Where(r => r.ProjectId == projectId && !r.IsDeleted)
                .OrderByDescending(r => r.Number)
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

        public async Task<TestRun> AddAsync(TestRun run)
        {
            var added = await _dbSet.AddAsync(run);
            await _context.SaveChangesAsync();
            return added.Entity;
        }

        public async Task<TestRun> UpdateAsync(TestRun run)
        {
            _dbSet.Update(run);
            await _context.SaveChangesAsync();
            return run;
        }

        public Task<TestRunStep?> GetStepByIdAsync(long stepId)
            => _context.Set<TestRunStep>().FirstOrDefaultAsync(s => s.Id == stepId);

        public async Task<TestRunStep> UpdateStepAsync(TestRunStep step)
        {
            _context.Set<TestRunStep>().Update(step);
            await _context.SaveChangesAsync();
            return step;
        }

        public async Task<bool> DeleteAsync(long id)
        {
            var run = await GetByIdAsync(id);
            if (run is null)
            {
                return false;
            }
            run.IsDeleted = true;
            return await _context.SaveChangesAsync() > 0;
        }
    }
}
