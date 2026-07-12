using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface IPlanningPokerSessionRepository
    {
        Task<PokerSession?> GetByIdAsync(long id);

        /// <summary>The caller's own room in a project, if they have one (one room per user).</summary>
        Task<PokerSession?> GetByProjectAndFacilitatorAsync(long projectId, Guid facilitatorUserId);

        /// <summary>All rooms of a project, newest first.</summary>
        Task<IReadOnlyList<PokerSession>> GetByProjectAsync(long projectId);

        Task<PokerSession> AddAsync(PokerSession session);
        Task<PokerSession> UpdateAsync(PokerSession session);

        /// <summary>Hard-removes the room (its votes are cleared separately first).</summary>
        Task DeleteAsync(PokerSession session);
    }
}
