using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class ProjectFavoriteRepository(ApplicationDbContext context) : IProjectFavoriteRepository
    {
        private readonly ApplicationDbContext _context = context;
        private readonly DbSet<ProjectFavorite> _dbSet = context.Set<ProjectFavorite>();

        public async Task<IReadOnlyList<long>> GetProjectIdsForUserAsync(Guid userId)
        {
            return await _dbSet
                .Where(f => f.UserId == userId)
                .OrderByDescending(f => f.CreatedAt)
                .Select(f => f.ProjectId)
                .ToListAsync();
        }

        public async Task<IReadOnlyList<Guid>> GetUserIdsForProjectAsync(long projectId)
        {
            return await _dbSet
                .Where(f => f.ProjectId == projectId)
                .Select(f => f.UserId)
                .ToListAsync();
        }

        public async Task AddAsync(long projectId, Guid userId)
        {
            // Re-starring is a no-op rather than an error, so the toggle is safe to retry.
            if (await _dbSet.AnyAsync(f => f.ProjectId == projectId && f.UserId == userId))
            {
                return;
            }
            await _dbSet.AddAsync(new ProjectFavorite
            {
                ProjectId = projectId,
                UserId = userId,
                CreatedAt = DateTime.UtcNow,
            });
            await _context.SaveChangesAsync();
        }

        public async Task RemoveAsync(long projectId, Guid userId)
        {
            await _dbSet
                .Where(f => f.ProjectId == projectId && f.UserId == userId)
                .ExecuteDeleteAsync();
        }

        public async Task RemoveForUsersAsync(long projectId, IReadOnlyCollection<Guid> userIds)
        {
            if (userIds.Count == 0)
            {
                return;
            }
            await _dbSet
                .Where(f => f.ProjectId == projectId && userIds.Contains(f.UserId))
                .ExecuteDeleteAsync();
        }
    }
}
