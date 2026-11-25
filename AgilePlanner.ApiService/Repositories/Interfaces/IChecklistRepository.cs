using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    /// <summary>
    /// Persistence for the lines of cards' checklists.
    /// </summary>
    public interface IChecklistRepository
    {
        /// <summary>
        /// A card's checklist, in order.
        /// </summary>
        Task<IReadOnlyList<CardChecklistItem>> GetByCardAsync(long cardId);

        /// <summary>
        /// The checklists of many cards at once, keyed by card id and in order. Cards with no
        /// checklist are absent. One query for a whole export, rather than one per card.
        /// </summary>
        Task<IReadOnlyDictionary<long, IReadOnlyList<CardChecklistItem>>> GetByCardsAsync(
            IReadOnlyCollection<long> cardIds);

        /// <summary>
        /// Done and total for each of the supplied cards that has a checklist; cards with none are
        /// absent. One grouped query for a page of cards.
        /// </summary>
        Task<Dictionary<long, ChecklistCounts>> CountByCardsAsync(IReadOnlyCollection<long> cardIds);

        Task<CardChecklistItem?> GetByIdAsync(long id);

        Task<CardChecklistItem> AddAsync(CardChecklistItem item);

        /// <summary>
        /// Inserts many items in one save (import).
        /// </summary>
        Task AddRangeAsync(IReadOnlyCollection<CardChecklistItem> items);

        /// <summary>
        /// Saves changes to items already loaded, in one save (an edit, or a new order).
        /// </summary>
        Task SaveAsync(IReadOnlyCollection<CardChecklistItem> items);

        Task<bool> DeleteAsync(long id);

        /// <summary>
        /// Removes every item of the given cards' checklists, in one save (an import that
        /// replaces them).
        /// </summary>
        Task RemoveForCardsAsync(IReadOnlyCollection<long> cardIds);
    }
}
