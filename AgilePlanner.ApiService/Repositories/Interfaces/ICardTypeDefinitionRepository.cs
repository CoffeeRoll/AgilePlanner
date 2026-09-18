using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    /// <summary>
    /// Persistence for project-defined custom card types. Built-ins live in code
    /// (<see cref="BuiltInCardTypes"/>) and are seeded as rows for FK integrity, but they're
    /// never served from here - only the customs (rows with a <c>ProjectId</c>).
    /// </summary>
    public interface ICardTypeDefinitionRepository
    {
        /// <summary>
        /// Every custom type (ProjectId set), across all projects. The catalog caches
        /// these per request and filters by the inheritance chain.
        /// </summary>
        Task<IReadOnlyList<CardTypeDefinition>> GetCustomAsync();
        Task<CardTypeDefinition?> GetByIdAsync(long id);
        Task<CardTypeDefinition> AddAsync(CardTypeDefinition definition);
        Task<CardTypeDefinition> UpdateAsync(CardTypeDefinition definition);
        Task RemoveAsync(CardTypeDefinition definition);
    }
}
