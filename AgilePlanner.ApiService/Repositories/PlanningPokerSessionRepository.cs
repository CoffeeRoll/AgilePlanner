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
    public class PlanningPokerSessionRepository(ApplicationDbContext context) : IPlanningPokerSessionRepository
    {
        private readonly ApplicationDbContext _context = context;
        private readonly DbSet<PokerSession> _dbSet = context.Set<PokerSession>();

        public Task<PokerSession?> GetByIdAsync(long id)
            => _dbSet.FirstOrDefaultAsync(s => s.Id == id);

        public Task<PokerSession?> GetByProjectAndFacilitatorAsync(long projectId, Guid facilitatorUserId)
            => _dbSet.FirstOrDefaultAsync(s => s.ProjectId == projectId && s.FacilitatorUserId == facilitatorUserId);

        public async Task<IReadOnlyList<PokerSession>> GetByProjectAsync(long projectId)
        {
            return await _dbSet
                .Where(s => s.ProjectId == projectId)
                .OrderByDescending(s => s.CreatedAt)
                .ToListAsync();
        }

        public async Task<PokerSession> AddAsync(PokerSession session)
        {
            var added = await _dbSet.AddAsync(session);
            await _context.SaveChangesAsync();
            return added.Entity;
        }

        public async Task<PokerSession> UpdateAsync(PokerSession session)
        {
            session.UpdatedAt = DateTime.UtcNow;
            _dbSet.Update(session);
            await _context.SaveChangesAsync();
            return session;
        }

        public async Task DeleteAsync(PokerSession session)
        {
            _dbSet.Remove(session);
            await _context.SaveChangesAsync();
        }
    }
}
