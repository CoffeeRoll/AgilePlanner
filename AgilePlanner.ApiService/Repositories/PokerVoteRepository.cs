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
    public class PokerVoteRepository(ApplicationDbContext context) : IPokerVoteRepository
    {
        private readonly ApplicationDbContext _context = context;
        private readonly DbSet<PokerVote> _dbSet = context.Set<PokerVote>();

        public async Task<IReadOnlyList<PokerVote>> GetForCardAsync(long cardId)
            => await _dbSet.Where(v => v.CardId == cardId).OrderBy(v => v.UpdatedAt).ToListAsync();

        /// <summary>One vote per user per card: update if it exists, otherwise insert.</summary>
        public async Task UpsertAsync(long cardId, Guid userId, int points)
        {
            var existing = await _dbSet.FirstOrDefaultAsync(v => v.CardId == cardId && v.UserId == userId);
            if (existing is null)
            {
                await _dbSet.AddAsync(new PokerVote
                {
                    CardId = cardId,
                    UserId = userId,
                    Points = points,
                    UpdatedAt = DateTime.UtcNow,
                });
            }
            else
            {
                existing.Points = points;
                existing.UpdatedAt = DateTime.UtcNow;
            }
            await _context.SaveChangesAsync();
        }

        public async Task ClearForCardAsync(long cardId)
        {
            var votes = await _dbSet.Where(v => v.CardId == cardId).ToListAsync();
            _dbSet.RemoveRange(votes);
            await _context.SaveChangesAsync();
        }
    }
}
