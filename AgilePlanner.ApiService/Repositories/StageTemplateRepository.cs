using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class StageTemplateRepository(ApplicationDbContext context) : IStageTemplateRepository
    {
        private readonly ApplicationDbContext _context = context;
        private readonly DbSet<PipelineStageTemplate> _dbSet = context.Set<PipelineStageTemplate>();

        public Task<PipelineStageTemplate?> GetByIdAsync(long id)
            => _dbSet.FirstOrDefaultAsync(t => t.Id == id && !t.IsDeleted);

        public async Task<IReadOnlyList<PipelineStageTemplate>> GetByProjectAsync(long projectId)
        {
            return await _dbSet
                .Where(t => t.ProjectId == projectId && !t.IsDeleted)
                .OrderBy(t => t.Number)
                .ToListAsync();
        }

        /// <summary>Includes soft-deleted rows so numbers are never reused.</summary>
        public async Task<int> GetMaxNumberAsync(long projectId)
        {
            return await _dbSet
                .Where(t => t.ProjectId == projectId)
                .Select(t => (int?)t.Number)
                .MaxAsync() ?? 0;
        }

        public async Task<PipelineStageTemplate> AddAsync(PipelineStageTemplate template)
        {
            var added = await _dbSet.AddAsync(template);
            await _context.SaveChangesAsync();
            return added.Entity;
        }

        public async Task<PipelineStageTemplate> UpdateAsync(PipelineStageTemplate template)
        {
            _dbSet.Update(template);
            await _context.SaveChangesAsync();
            return template;
        }

        public async Task<bool> DeleteAsync(long id)
        {
            var template = await GetByIdAsync(id);
            if (template is null)
            {
                return false;
            }
            template.IsDeleted = true;
            return await _context.SaveChangesAsync() > 0;
        }
    }
}
