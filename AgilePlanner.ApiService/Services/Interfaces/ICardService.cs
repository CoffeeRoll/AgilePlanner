using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface ICardService
    {
        Task<CardDto> AddAsync(CreateCardDto cardDto, string createdBy);
        Task<CardDto?> AssignToParentAsync(long id, long? parentId);
        Task<CardDto?> AssignToSprintAsync(long id, long? sprintId);
        Task<CardDto?> AssignToUserAsync(long id, Guid? userId);
        Task<bool> DeleteAsync(long id);
        Task<IReadOnlyList<CardDto>> GetAssignedToAsync(Guid userId, IReadOnlyCollection<long> projectIds);
        Task<IReadOnlyList<CardDto>> GetBacklogAsync(long projectId);
        Task<CardDto?> SetStateAsync(long id, string state);
        Task<IReadOnlyList<CardDto>> GetByBoardAsync(long boardId);
        Task<IReadOnlyList<CardDto>> GetByProjectAsync(long projectId);

        /// <summary>
        /// The project's CONTAINER cards (epics, and any custom type that can hold children -
        /// never timeline markers), each enriched with its contents roll-up.
        /// </summary>
        /// <remarks>
        /// Container-ness comes from the card-type catalog's capability flag, not from the built-in
        /// Epic enum value, so a project's custom container types appear here by construction rather
        /// than by someone remembering to add them.
        /// </remarks>
        Task<EpicsResultDto> GetEpicsAsync(long projectId);

        /// <summary>
        /// The work inside one epic - or, with a null epicId, the work in no epic at all
        /// (the bucket where things go missing). Same predicate as the roll-up.
        /// </summary>
        Task<IReadOnlyList<CardDto>> GetEpicItemsAsync(long projectId, long? epicId);

        /// <summary>
        /// The work in no container on a level, in the project's order: a level's
        /// "No {level}" page. Empty when there is no such level.
        /// </summary>
        Task<IReadOnlyList<CardDto>> GetOutsideLevelAsync(long projectId, long levelId);

        /// <summary>
        /// The project's archive: soft-deleted cards, or closed work.
        /// </summary>
        Task<IReadOnlyList<CardDto>> GetArchivedAsync(long projectId, bool deleted);

        /// <summary>
        /// The project owning a DELETED card - the permission gate for restore, which by
        /// definition acts on rows every other lookup hides (so <c>GetProjectIdAsync</c> returns
        /// null for them and would refuse every restore).
        /// </summary>
        Task<long?> GetDeletedProjectIdAsync(long id);

        /// <summary>
        /// Brings a soft-deleted card back, to the BACKLOG. Null when it does not exist or was never
        /// deleted.
        /// </summary>
        /// <remarks>
        /// This is the recovery the project settings page promises ("Archive (recoverable)") and
        /// the delete dialog names ("recoverable from the Archive page").
        /// </remarks>
        Task<CardDto?> RestoreAsync(long id);
        Task<IReadOnlyList<CardDto>> GetBySprintAsync(long sprintId);
        Task<long?> GetProjectIdAsync(long cardId);
        /// <summary>
        /// The card's project id and built-in type only - for permission gates, which
        /// don't need the enriched DTO. The type is null for a custom type.
        /// </summary>
        Task<(long ProjectId, CardTypeKind Kind)?> GetProjectAndKindAsync(long cardId);
        Task<CardDto?> GetDtoAsync(long id);
        /// <summary>
        /// Ref lookup ("LAND-1"): project key (case-insensitive) + number.
        /// </summary>
        Task<CardDto?> GetDtoByRefAsync(string projectKey, int number);
        Task<CardDto?> MoveAsync(long id, MoveCardDto move);
        Task<CardDto?> ReorderAsync(long id, ReorderCardDto dto);
        Task<CardDto?> ScheduleAsync(long id, ScheduleCardDto dto);
        Task<IReadOnlyList<CardDto>> SearchAsync(long projectId, string term, long? typeId, int limit);
        Task<IReadOnlyList<CardDto>> SearchAcrossAsync(IReadOnlyCollection<long> projectIds, string term, long? typeId, int limit);
        /// <summary>
        /// Advanced search (filters + sort + paging) over a pre-resolved project scope.
        /// </summary>
        Task<QueryCardsResultDto> QueryAsync(Repositories.Interfaces.CardQuery query);

        /// <summary>
        /// Runs a resolved search (Specs/AdvancedSearch.md) and enriches the page it returns.
        /// </summary>
        Task<QueryCardsResultDto> QueryAsync(Repositories.Search.CardSearch search);
        Task<CardDto?> SetFlagsAsync(long id, FlagCardDto dto);
        Task<CardDto?> UpdateAsync(long id, UpdateCardDto dto);
    }
}