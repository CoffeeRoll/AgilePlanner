using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface ICardLinkRepository
    {
        Task<CardLink> AddAsync(CardLink link);
        Task<bool> DeleteAsync(long id);
        Task DeleteForCardAsync(long cardId);
        Task<bool> ExistsBetweenAsync(long a, long b);
        Task<CardLink?> GetByIdAsync(long id);
        Task<IReadOnlyList<CardLink>> GetForCardAsync(long cardId);
    }
}