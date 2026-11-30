using AgilePlanner.Dtos.Planner;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface ICardLinkService
    {
        Task<CardLinkDto?> AddAsync(CreateCardLinkDto dto);
        Task<bool> DeleteAsync(long id);

        /// <summary>
        /// A link's two ends, or null when there is no such link.
        /// </summary>
        Task<(long SourceCardId, long TargetCardId)?> GetEndsAsync(long id);

        /// <summary>
        /// Changes a link's type, swaps its ends, or both. Null when the link or the type is gone.
        /// </summary>
        Task<CardLinkDto?> UpdateAsync(long id, UpdateCardLinkDto dto);
        /// <summary>
        /// Lists a card's links, hiding any whose other end the caller can't see;
        /// the visibility check comes in as a delegate (null = no filtering).
        /// </summary>
        Task<IReadOnlyList<CardLinkDto>> GetForCardAsync(long cardId, Func<long, Task<bool>>? canAccessProject);
        Task<long?> GetProjectIdForCardAsync(long cardId);
        Task<long?> GetProjectIdForLinkAsync(long linkId);
        Task<IReadOnlyList<long>> GetProjectIdsForLinkAsync(long linkId);
    }
}