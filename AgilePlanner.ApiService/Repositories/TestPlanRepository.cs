using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class TestPlanRepository(ApplicationDbContext context) : ITestPlanRepository
    {
        private readonly ApplicationDbContext _context = context;
        private readonly DbSet<TestPlan> _dbSet = context.Set<TestPlan>();

        public Task<TestPlan?> GetByIdAsync(long id)
            => _dbSet.FirstOrDefaultAsync(t => t.Id == id && !t.IsDeleted);

        public Task<TestPlan?> GetByNumberAsync(long projectId, int number)
            => _dbSet.FirstOrDefaultAsync(t => t.ProjectId == projectId && t.Number == number && !t.IsDeleted);

        public async Task<IReadOnlyList<TestPlan>> GetByProjectAsync(long projectId)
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

        public async Task<TestPlan> AddAsync(TestPlan plan)
        {
            var added = await _dbSet.AddAsync(plan);
            await _context.SaveChangesAsync();
            return added.Entity;
        }

        public async Task<TestPlan> UpdateAsync(TestPlan plan)
        {
            _dbSet.Update(plan);
            await _context.SaveChangesAsync();
            return plan;
        }

        public async Task<bool> DeleteAsync(long id)
        {
            var plan = await GetByIdAsync(id);
            if (plan is null)
            {
                return false;
            }
            plan.IsDeleted = true;
            return await _context.SaveChangesAsync() > 0;
        }

        public async Task<IReadOnlyList<TestPlanStep>> GetStepsAsync(long testPlanId)
        {
            return await _context.Set<TestPlanStep>()
                .Where(s => s.TestPlanId == testPlanId)
                .OrderBy(s => s.Position)
                .ToListAsync();
        }

        public async Task<IReadOnlyList<TestPlanStepRef>> GetStepRefsForPlansAsync(IReadOnlyCollection<long> planIds)
        {
            if (planIds.Count == 0)
            {
                return [];
            }
            return await _context.Set<TestPlanStep>()
                .Where(s => planIds.Contains(s.TestPlanId))
                .Select(s => new TestPlanStepRef(s.TestPlanId, s.TestStepTemplateId))
                .ToListAsync();
        }

        public async Task<IReadOnlyDictionary<long, int>> GetTemplateReferenceCountsAsync(long projectId)
        {
            var rows = await (
                from s in _context.Set<TestPlanStep>()
                join p in _dbSet on s.TestPlanId equals p.Id
                where s.TestStepTemplateId != null && !p.IsDeleted && p.ProjectId == projectId
                group s by s.TestStepTemplateId!.Value into g
                select new { TemplateId = g.Key, Count = g.Select(x => x.TestPlanId).Distinct().Count() })
                .ToListAsync();
            return rows.ToDictionary(r => r.TemplateId, r => r.Count);
        }

        public async Task<IReadOnlyList<TestPlanStep>> ReplaceStepsAsync(long testPlanId, IReadOnlyList<TestPlanStep> desired)
        {
            var steps = _context.Set<TestPlanStep>();
            var existing = await steps.Where(s => s.TestPlanId == testPlanId).ToListAsync();
            var existingById = existing.ToDictionary(s => s.Id);
            var keptIds = new HashSet<long>();

            for (var i = 0; i < desired.Count; i++)
            {
                var want = desired[i];
                if (want.Id != 0 && existingById.TryGetValue(want.Id, out var current))
                {
                    current.Position = i;
                    current.TestStepTemplateId = want.TestStepTemplateId;
                    current.Description = want.Description;
                    current.ExpectedResult = want.ExpectedResult;
                    current.Notes = want.Notes;
                    current.ImageDataUrl = want.ImageDataUrl;
                    keptIds.Add(current.Id);
                }
                else
                {
                    await steps.AddAsync(new TestPlanStep
                    {
                        TestPlanId = testPlanId,
                        Position = i,
                        TestStepTemplateId = want.TestStepTemplateId,
                        Description = want.Description,
                        ExpectedResult = want.ExpectedResult,
                        Notes = want.Notes,
                        ImageDataUrl = want.ImageDataUrl,
                    });
                }
            }

            steps.RemoveRange(existing.Where(s => !keptIds.Contains(s.Id)));
            await _context.SaveChangesAsync();
            return await GetStepsAsync(testPlanId);
        }
    }
}
