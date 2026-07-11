using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class PipelineRepository(ApplicationDbContext context) : IPipelineRepository
    {
        private readonly ApplicationDbContext _context = context;
        private readonly DbSet<Pipeline> _dbSet = context.Set<Pipeline>();

        public Task<Pipeline?> GetByIdAsync(long id)
            => _dbSet.FirstOrDefaultAsync(p => p.Id == id && !p.IsDeleted);

        public Task<Pipeline?> GetByNumberAsync(long projectId, int number)
            => _dbSet.FirstOrDefaultAsync(p => p.ProjectId == projectId && p.Number == number && !p.IsDeleted);

        public async Task<IReadOnlyList<Pipeline>> GetByProjectAsync(long projectId)
        {
            return await _dbSet
                .Where(p => p.ProjectId == projectId && !p.IsDeleted)
                .OrderBy(p => p.Number)
                .ToListAsync();
        }

        /// <summary>Includes soft-deleted rows so numbers are never reused.</summary>
        public async Task<int> GetMaxNumberAsync(long projectId)
        {
            return await _dbSet
                .Where(p => p.ProjectId == projectId)
                .Select(p => (int?)p.Number)
                .MaxAsync() ?? 0;
        }

        public async Task<Pipeline> AddAsync(Pipeline pipeline)
        {
            var added = await _dbSet.AddAsync(pipeline);
            await _context.SaveChangesAsync();
            return added.Entity;
        }

        public async Task<Pipeline> UpdateAsync(Pipeline pipeline)
        {
            _dbSet.Update(pipeline);
            await _context.SaveChangesAsync();
            return pipeline;
        }

        public async Task<bool> DeleteAsync(long id)
        {
            var pipeline = await GetByIdAsync(id);
            if (pipeline is null)
            {
                return false;
            }
            pipeline.IsDeleted = true;
            return await _context.SaveChangesAsync() > 0;
        }
    }
}
