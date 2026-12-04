using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface ICardLinkRepository
    {
        Task<CardLink> AddAsync(CardLink link);

        /// <summary>
        /// Inserts many links in one save (import).
        /// </summary>
        Task AddRangeAsync(IReadOnlyCollection<CardLink> links);

        Task<bool> DeleteAsync(long id);
        Task DeleteForCardAsync(long cardId);
        Task<bool> ExistsBetweenAsync(long a, long b);
        Task<CardLink?> GetByIdAsync(long id);
        Task<CardLink> UpdateAsync(CardLink link);
        Task<IReadOnlyList<CardLink>> GetForCardAsync(long cardId);

        /// <summary>
        /// Every link touching any of the given cards, deduplicated - one query for a
        /// whole export rather than one per card. A link between two of them appears once.
        /// </summary>
        Task<IReadOnlyList<CardLink>> GetForCardsAsync(IReadOnlyCollection<long> cardIds);
    }
}