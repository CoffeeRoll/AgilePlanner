using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface ICommentRepository : IRepository<CardComment>
    {
        Task<Dictionary<long, int>> CountByCardsAsync(IReadOnlyCollection<long> cardIds);
        Task<IReadOnlyList<CardComment>> GetByCardAsync(long cardId);

        /// <summary>
        /// The comments of many cards at once, keyed by card id and oldest first. Cards
        /// with no comments are absent. One query for a whole export, rather than one per card.
        /// </summary>
        Task<IReadOnlyDictionary<long, IReadOnlyList<CardComment>>> GetByCardsAsync(
            IReadOnlyCollection<long> cardIds);

        /// <summary>
        /// Inserts many comments in one save (import).
        /// </summary>
        Task AddRangeAsync(IReadOnlyCollection<CardComment> comments);

        Task HardDeleteForCardAsync(long cardId);
    }
}