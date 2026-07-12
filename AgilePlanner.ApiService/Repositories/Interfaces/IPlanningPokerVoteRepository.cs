using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface IPlanningPokerVoteRepository
    {
        Task<IReadOnlyList<PokerVote>> GetForSessionAsync(long sessionId);
        Task UpsertAsync(long sessionId, Guid userId, string value);
        Task ClearForSessionAsync(long sessionId);
        Task<int> CountForSessionAsync(long sessionId);
    }
}
