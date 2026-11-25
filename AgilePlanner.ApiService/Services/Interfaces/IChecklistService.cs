using AgilePlanner.Dtos.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    /// <summary>
    /// A card's checklist: the lines to tick off on the way to finishing it.
    /// </summary>
    public interface IChecklistService
    {
        Task<IReadOnlyList<ChecklistItemDto>> GetAsync(long cardId);

        /// <summary>
        /// Adds an open item at the end of the card's checklist.
        /// </summary>
        Task<ChecklistItemDto> AddAsync(long cardId, CreateChecklistItemDto dto);

        /// <summary>
        /// Renames an item or ticks it off. Null when the card has no such item.
        /// </summary>
        Task<ChecklistItemDto?> UpdateAsync(long cardId, long itemId, UpdateChecklistItemDto dto);

        /// <summary>
        /// False when the card has no such item.
        /// </summary>
        Task<bool> DeleteAsync(long cardId, long itemId);

        /// <summary>
        /// Puts the card's items in the given order, which must name each of them once.
        /// </summary>
        Task<IReadOnlyList<ChecklistItemDto>> ReorderAsync(long cardId, IReadOnlyList<long> itemIds);
    }
}
