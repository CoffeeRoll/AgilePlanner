using AgilePlanner.Dtos.Planner;
using System;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface IPokerService
    {
        Task<bool> CastAsync(long cardId, Guid userId, int points);
        Task<bool> ClearAsync(long cardId);
        Task<PokerStateDto?> GetStateAsync(long cardId, Guid? viewerId);
        Task<bool> RevealAsync(long cardId);
    }
}