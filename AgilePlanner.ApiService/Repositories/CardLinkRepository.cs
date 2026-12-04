using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class CardLinkRepository(ApplicationDbContext context) : ICardLinkRepository
    {
        private readonly ApplicationDbContext _context = context;
        private readonly DbSet<CardLink> _dbSet = context.Set<CardLink>();

        public Task<CardLink?> GetByIdAsync(long id)
            => _dbSet.FirstOrDefaultAsync(l => l.Id == id);

        public async Task<IReadOnlyList<CardLink>> GetForCardAsync(long cardId)
        {
            return await _dbSet
                .Where(l => l.SourceCardId == cardId || l.TargetCardId == cardId)
                .ToListAsync();
        }

        public async Task<IReadOnlyList<CardLink>> GetForCardsAsync(IReadOnlyCollection<long> cardIds)
        {
            if (cardIds.Count == 0)
            {
                return [];
            }
            return await _dbSet
                .Where(l => cardIds.Contains(l.SourceCardId) || cardIds.Contains(l.TargetCardId))
                .OrderBy(l => l.Id)
                .ToListAsync();
        }

        /// <summary>
        /// True when a link between the two cards already exists in either direction.
        /// </summary>
        public Task<bool> ExistsBetweenAsync(long a, long b)
            => _dbSet.AnyAsync(l =>
                (l.SourceCardId == a && l.TargetCardId == b) ||
                (l.SourceCardId == b && l.TargetCardId == a));

        public async Task<CardLink> AddAsync(CardLink link)
        {
            var added = await _dbSet.AddAsync(link);
            await _context.SaveChangesAsync();
            return added.Entity;
        }

        public async Task<CardLink> UpdateAsync(CardLink link)
        {
            _dbSet.Update(link);
            await _context.SaveChangesAsync();
            return link;
        }

        public async Task AddRangeAsync(IReadOnlyCollection<CardLink> links)
        {
            if (links.Count == 0)
            {
                return;
            }
            await _dbSet.AddRangeAsync(links);
            await _context.SaveChangesAsync();
        }

        /// <summary>
        /// Removes every link touching a card (hard-delete path).
        /// </summary>
        public async Task DeleteForCardAsync(long cardId)
        {
            var links = await _dbSet
                .Where(l => l.SourceCardId == cardId || l.TargetCardId == cardId)
                .ToListAsync();
            _dbSet.RemoveRange(links);
            await _context.SaveChangesAsync();
        }

        public async Task<bool> DeleteAsync(long id)
        {
            var link = await GetByIdAsync(id);
            if (link is null)
            {
                return false;
            }
            _dbSet.Remove(link);
            return await _context.SaveChangesAsync() > 0;
        }
    }
}
