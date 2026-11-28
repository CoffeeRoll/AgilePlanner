using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    /// <summary>
    /// The outcome of deleting a card type, so the controller can map it to a status.
    /// </summary>
    public enum CardTypeDeleteResult { Deleted, NotFound, BuiltIn, InUse }

    /// <summary>
    /// The single source for "what can this card type do". Behavior across the app asks the
    /// catalog (e.g. <see cref="IsSchedulableAsync"/>) instead of checking specific types, so a
    /// custom type resolves correctly everywhere. Every type resolves from a per-request cache of
    /// the definition rows and the levels they sit on. Also owns custom-type CRUD (project admins).
    /// </summary>
    public interface ICardTypeCatalog
    {
        /// <summary>
        /// The effective type list for a project: the built-ins plus the custom types
        /// owned by the project or any ancestor program (for the picker and search filter).
        /// </summary>
        Task<IReadOnlyList<CardTypeDefinitionDto>> GetForProjectAsync(long projectId);

        /// <summary>
        /// The hierarchy's levels, lowest rank first. Application-wide.
        /// </summary>
        Task<IReadOnlyList<HierarchyLevelDto>> GetLevelsAsync();

        /// <summary>
        /// The built-in types, for a system admin to edit.
        /// </summary>
        Task<IReadOnlyList<CardTypeDefinitionDto>> GetBuiltInsAsync();

        /// <summary>
        /// Edits a built-in type (system admins). Null when it is not one.
        /// </summary>
        Task<CardTypeDefinitionDto?> UpdateBuiltInAsync(long typeId, UpsertCardTypeDto dto);

        /// <summary>
        /// Hides a type the project can see from its pickers, or shows it again. False when the
        /// project cannot see the type.
        /// </summary>
        Task<bool> SetHiddenAsync(long projectId, long typeId, bool hidden);

        /// <summary>
        /// The capabilities of a card type by id (built-in enum value or custom row id),
        /// falling back to Task for an unknown id so callers never null-check.
        /// </summary>
        Task<CardTypeInfo> ResolveAsync(long cardTypeId);

        /// <summary>
        /// Eligible for backlog / sprints / board (a real work item).
        /// </summary>
        Task<bool> IsSchedulableAsync(long cardTypeId);

        /// <summary>
        /// Timeline-only single-date marker (never on backlog/board).
        /// </summary>
        Task<bool> IsMarkerAsync(long cardTypeId);

        /// <summary>
        /// May hold child cards (epic membership, subtasks).
        /// </summary>
        Task<bool> CanContainChildrenAsync(long cardTypeId);

        /// <summary>
        /// Completion derives from children.
        /// </summary>
        Task<bool> RollsUpCompletionAsync(long cardTypeId);

        /// <summary>
        /// Creates a custom type for a project, presetting capabilities from its base kind.
        /// </summary>
        Task<CardTypeDefinitionDto> CreateAsync(long projectId, UpsertCardTypeDto dto);

        /// <summary>
        /// Renames/recolors a custom type (its kind and capabilities are fixed). Returns
        /// null when the id isn't a custom type of the project.
        /// </summary>
        Task<CardTypeDefinitionDto?> UpdateAsync(long projectId, long typeId, UpsertCardTypeDto dto);

        /// <summary>
        /// Deletes a custom type, blocked for built-ins and for types still in use.
        /// </summary>
        Task<CardTypeDeleteResult> DeleteAsync(long projectId, long typeId);
    }
}
