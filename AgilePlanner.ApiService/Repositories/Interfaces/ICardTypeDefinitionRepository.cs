using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    /// <summary>
    /// Persistence for card types, built-in and custom, and for the hierarchy levels they sit on.
    /// </summary>
    public interface ICardTypeDefinitionRepository
    {
        /// <summary>
        /// Every type row, built-in and custom. The catalog reads these once per request.
        /// </summary>
        Task<IReadOnlyList<CardTypeDefinition>> GetAllAsync();

        /// <summary>
        /// The hierarchy's levels, lowest rank first.
        /// </summary>
        Task<IReadOnlyList<HierarchyLevel>> GetLevelsAsync();

        /// <summary>
        /// Every container type's list of the types it may hold.
        /// </summary>
        Task<IReadOnlyList<CardTypeAllowedChild>> GetAllowedChildrenAsync();
        Task<CardTypeDefinition?> GetByIdAsync(long id);
        Task<CardTypeDefinition> AddAsync(CardTypeDefinition definition);
        Task<CardTypeDefinition> UpdateAsync(CardTypeDefinition definition);
        Task RemoveAsync(CardTypeDefinition definition);
    }
}
