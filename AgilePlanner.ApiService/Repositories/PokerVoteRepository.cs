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
    public class PokerVoteRepository(ApplicationDbContext context) : IPlanningPokerVoteRepository
    {
        private readonly ApplicationDbContext _context = context;
        private readonly DbSet<PokerVote> _dbSet = context.Set<PokerVote>();

        public async Task<IReadOnlyList<PokerVote>> GetForSessionAsync(long sessionId)
            => await _dbSet.Where(v => v.PokerSessionId == sessionId).OrderBy(v => v.UpdatedAt).ToListAsync();

        /// <summary>One vote per user per session: update if it exists, otherwise insert.</summary>
        public async Task UpsertAsync(long sessionId, Guid userId, string value)
        {
            var existing = await _dbSet.FirstOrDefaultAsync(v => v.PokerSessionId == sessionId && v.UserId == userId);
            if (existing is null)
            {
                await _dbSet.AddAsync(new PokerVote
                {
                    PokerSessionId = sessionId,
                    UserId = userId,
                    Value = value,
                    UpdatedAt = DateTime.UtcNow,
                });
            }
            else
            {
                existing.Value = value;
                existing.UpdatedAt = DateTime.UtcNow;
            }
            await _context.SaveChangesAsync();
        }

        public async Task ClearForSessionAsync(long sessionId)
        {
            var votes = await _dbSet.Where(v => v.PokerSessionId == sessionId).ToListAsync();
            _dbSet.RemoveRange(votes);
            await _context.SaveChangesAsync();
        }

        public Task<int> CountForSessionAsync(long sessionId)
            => _dbSet.CountAsync(v => v.PokerSessionId == sessionId);
    }
}
