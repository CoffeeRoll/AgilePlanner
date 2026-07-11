using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface IPokerVoteRepository
    {
        Task ClearForCardAsync(long cardId);
        Task<IReadOnlyList<PokerVote>> GetForCardAsync(long cardId);
        Task UpsertAsync(long cardId, Guid userId, int points);
    }
}