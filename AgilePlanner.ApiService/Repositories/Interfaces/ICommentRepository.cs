using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface ICommentRepository : IRepository<CardComment>
    {
        Task<Dictionary<long, int>> CountByCardsAsync(IReadOnlyCollection<long> cardIds);
        Task<IReadOnlyList<CardComment>> GetByCardAsync(long cardId);
        Task HardDeleteForCardAsync(long cardId);
    }
}