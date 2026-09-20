using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories
{
    public class CommentRepository(ApplicationDbContext context) : RepositoryBase<CardComment>(context), ICommentRepository
    {
        public async Task<IReadOnlyList<CardComment>> GetByCardAsync(long cardId)
        {
            return await _dbSet
                .Where(c => !c.IsDeleted && c.CardId == cardId)
                .OrderBy(c => c.CreatedAt)
                .ToListAsync();
        }

        public async Task<IReadOnlyDictionary<long, IReadOnlyList<CardComment>>> GetByCardsAsync(
            IReadOnlyCollection<long> cardIds)
        {
            if (cardIds.Count == 0)
            {
                return new Dictionary<long, IReadOnlyList<CardComment>>();
            }

            var comments = await _dbSet
                .Where(c => !c.IsDeleted && cardIds.Contains(c.CardId))
                .OrderBy(c => c.CreatedAt)
                .ToListAsync();

            return comments
                .GroupBy(c => c.CardId)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<CardComment>)g.ToList());
        }

        public async Task AddRangeAsync(IReadOnlyCollection<CardComment> comments)
        {
            if (comments.Count == 0)
            {
                return;
            }
            await _dbSet.AddRangeAsync(comments);
            await _context.SaveChangesAsync();
        }

        /// <summary>
        /// Permanently removes all comments of a card (hard-delete path).
        /// </summary>
        public async Task HardDeleteForCardAsync(long cardId)
        {
            var comments = await _dbSet.Where(c => c.CardId == cardId).ToListAsync();
            _dbSet.RemoveRange(comments);
            await _context.SaveChangesAsync();
        }

        /// <summary>
        /// Returns a map of cardId -> comment count for the supplied cards.
        /// </summary>
        public async Task<Dictionary<long, int>> CountByCardsAsync(IReadOnlyCollection<long> cardIds)
        {
            if (cardIds.Count == 0)
            {
                return [];
            }

            return await _dbSet
                .Where(c => !c.IsDeleted && cardIds.Contains(c.CardId))
                .GroupBy(c => c.CardId)
                .Select(g => new { CardId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.CardId, x => x.Count);
        }
    }
}
