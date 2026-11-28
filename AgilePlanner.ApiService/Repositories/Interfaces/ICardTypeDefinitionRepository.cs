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

        /// <summary>
        /// The types hidden by any of the given projects.
        /// </summary>
        Task<IReadOnlyList<ProjectHiddenCardType>> GetHiddenAsync(IReadOnlyCollection<long> projectIds);

        /// <summary>
        /// Hides a type in a project, or shows it again.
        /// </summary>
        Task SetHiddenAsync(long projectId, long cardTypeId, bool hidden);

        /// <summary>
        /// Replaces the list of types a container type may hold.
        /// </summary>
        Task ReplaceAllowedChildrenAsync(long parentTypeId, IReadOnlyCollection<long> childTypeIds);

        Task<HierarchyLevel> AddLevelAsync(HierarchyLevel level);

        /// <summary>
        /// Saves levels already loaded, one at a time in the order given, so that ranks moving up
        /// never meet a rank still taken.
        /// </summary>
        Task SaveLevelsAsync(IReadOnlyList<HierarchyLevel> levels);

        Task RemoveLevelAsync(HierarchyLevel level);

        /// <summary>
        /// Whether any type sits on the level.
        /// </summary>
        Task<bool> AnyTypeOnLevelAsync(long levelId);
        Task<CardTypeDefinition?> GetByIdAsync(long id);
        Task<CardTypeDefinition> AddAsync(CardTypeDefinition definition);
        Task<CardTypeDefinition> UpdateAsync(CardTypeDefinition definition);
        Task RemoveAsync(CardTypeDefinition definition);
    }
}
