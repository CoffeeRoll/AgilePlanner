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
    /// Reusable step sets. Soft-deleted, so this one belongs on <see cref="RepositoryBase{T}"/>
    /// rather than the hard-delete base: its numbers must never be reused, which only works while
    /// the old rows are still there.
    /// </summary>
    public class TestStepTemplateRepository(ApplicationDbContext context)
        : RepositoryBase<TestStepTemplate>(context), ITestStepTemplateRepository
    {
        public async Task<IReadOnlyList<TestStepTemplate>> GetByProjectAsync(long projectId)
        {
            return await _dbSet
                .Where(t => t.ProjectId == projectId && !t.IsDeleted)
                .OrderBy(t => t.Number)
                .ToListAsync();
        }

        /// <summary>
        /// Includes soft-deleted rows so numbers are never reused.
        /// </summary>
        public async Task<int> GetMaxNumberAsync(long projectId)
        {
            return await _dbSet
                .Where(t => t.ProjectId == projectId)
                .Select(t => (int?)t.Number)
                .MaxAsync() ?? 0;
        }

        public Task AddNumberedAsync(TestStepTemplate template) => NumberedInsert.SaveAsync(
            _context, [template], () => GetMaxNumberAsync(template.ProjectId), ApplicationDbContext.TestStepTemplateNumberIndex);
    }
}
