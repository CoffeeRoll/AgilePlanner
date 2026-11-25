using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class ChecklistRepository(ApplicationDbContext context)
        : HardDeleteRepositoryBase<CardChecklistItem>(context), IChecklistRepository
    {
        public async Task<IReadOnlyList<CardChecklistItem>> GetByCardAsync(long cardId)
            => await _dbSet
                .Where(i => i.CardId == cardId)
                .OrderBy(i => i.Position)
                .ThenBy(i => i.Id)
                .ToListAsync();

        public async Task<IReadOnlyDictionary<long, IReadOnlyList<CardChecklistItem>>> GetByCardsAsync(
            IReadOnlyCollection<long> cardIds)
        {
            if (cardIds.Count == 0)
            {
                return new Dictionary<long, IReadOnlyList<CardChecklistItem>>();
            }

            var items = await _dbSet
                .Where(i => cardIds.Contains(i.CardId))
                .OrderBy(i => i.Position)
                .ThenBy(i => i.Id)
                .ToListAsync();

            return items
                .GroupBy(i => i.CardId)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<CardChecklistItem>)g.ToList());
        }

        public async Task<Dictionary<long, ChecklistCounts>> CountByCardsAsync(IReadOnlyCollection<long> cardIds)
        {
            if (cardIds.Count == 0)
            {
                return [];
            }

            return await _dbSet
                .Where(i => cardIds.Contains(i.CardId))
                .GroupBy(i => i.CardId)
                .Select(g => new { CardId = g.Key, Done = g.Count(i => i.IsDone), Total = g.Count() })
                .ToDictionaryAsync(x => x.CardId, x => new ChecklistCounts(x.Done, x.Total));
        }

        public async Task AddRangeAsync(IReadOnlyCollection<CardChecklistItem> items)
        {
            if (items.Count == 0)
            {
                return;
            }
            await _dbSet.AddRangeAsync(items);
            await _context.SaveChangesAsync();
        }

        public async Task RemoveForCardsAsync(IReadOnlyCollection<long> cardIds)
        {
            if (cardIds.Count == 0)
            {
                return;
            }
            _dbSet.RemoveRange(await _dbSet.Where(i => cardIds.Contains(i.CardId)).ToListAsync());
            await _context.SaveChangesAsync();
        }

        public async Task SaveAsync(IReadOnlyCollection<CardChecklistItem> items)
        {
            _dbSet.UpdateRange(items);
            await _context.SaveChangesAsync();
        }
    }
}
