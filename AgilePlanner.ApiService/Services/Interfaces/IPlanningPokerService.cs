using AgilePlanner.Dtos.Planner;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface IPlanningPokerService
    {
        Task<long?> GetProjectIdAsync(long sessionId);
        Task<Guid?> GetFacilitatorAsync(long sessionId);
        Task<IReadOnlyList<PokerSessionSummaryDto>> GetOpenSessionsAsync(long projectId);
        Task<PokerSessionDto> CreateAsync(long projectId, Guid facilitatorId, string facilitatorName);
        Task<PokerSessionDto?> GetSessionAsync(long sessionId, Guid? viewerId);
        Task<bool> SelectCardAsync(long sessionId, long cardId);
        Task<bool> CastAsync(long sessionId, Guid userId, string value);
        Task<bool> RevealAsync(long sessionId);
        Task<bool> ClearAsync(long sessionId);
        Task<bool> ApplyPointsAsync(long sessionId, int points);
        Task<bool> EndAsync(long sessionId);
    }
}
