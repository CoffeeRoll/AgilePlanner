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
    public class MembershipRepository(ApplicationDbContext context) : IMembershipRepository
    {
        private readonly ApplicationDbContext _context = context;
        private readonly DbSet<ProjectMember> _dbSet = context.Set<ProjectMember>();

        public async Task<ProjectMember?> GetAsync(long projectId, Guid userId)
        {
            return await _dbSet.FirstOrDefaultAsync(m => m.ProjectId == projectId && m.UserId == userId);
        }

        public async Task<IReadOnlyList<ProjectMember>> GetByProjectAsync(long projectId)
        {
            return await _dbSet
                .Include(m => m.User)
                .Where(m => m.ProjectId == projectId)
                .ToListAsync();
        }

        public async Task<IReadOnlyList<long>> GetProjectIdsForUserAsync(Guid userId)
        {
            return await _dbSet
                .Where(m => m.UserId == userId)
                .Select(m => m.ProjectId)
                .ToListAsync();
        }

        public async Task<ProjectMember> AddAsync(ProjectMember member)
        {
            var added = await _dbSet.AddAsync(member);
            await _context.SaveChangesAsync();
            return added.Entity;
        }

        public async Task<ProjectMember> UpdateAsync(ProjectMember member)
        {
            _dbSet.Update(member);
            await _context.SaveChangesAsync();
            return member;
        }

        public async Task<bool> RemoveAsync(long projectId, Guid userId)
        {
            var member = await GetAsync(projectId, userId);
            if (member is null)
            {
                return false;
            }
            _dbSet.Remove(member);
            return await _context.SaveChangesAsync() > 0;
        }

        public async Task<int> CountAdminsAsync(long projectId)
        {
            return await _dbSet.CountAsync(m => m.ProjectId == projectId && m.Role == ProjectRole.Admin);
        }
    }
}
