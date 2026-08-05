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
        Task<CardDto?> AssignToEpicAsync(long id, long? epicId);
        Task<CardDto?> AssignToParentAsync(long id, long? parentId);
        Task<CardDto?> AssignToProgramEpicAsync(long id, long? programEpicId);
        Task<CardDto?> AssignToSprintAsync(long id, long? sprintId);
        Task<CardDto?> AssignToUserAsync(long id, Guid? userId);
        Task<bool> DeleteAsync(long id);
        Task<IReadOnlyList<CardDto>> GetAssignedToAsync(Guid userId, IReadOnlyCollection<long> projectIds);
        Task<IReadOnlyList<CardDto>> GetBacklogAsync(long projectId);
        Task<IReadOnlyList<CardDto>> GetByParentAsync(long parentId);
        Task<CardDto?> SetStateAsync(long id, string state);
        Task<IReadOnlyList<CardDto>> GetByBoardAsync(long boardId);
        Task<IReadOnlyList<CardDto>> GetByProjectAsync(long projectId);
        Task<IReadOnlyList<CardDto>> GetBySprintAsync(long sprintId);
        Task<long?> GetProjectIdAsync(long cardId);
        /// <summary>The card's project id and built-in type only — for permission gates, which
        /// don't need the enriched DTO. The type is null for a custom type.</summary>
        Task<(long ProjectId, CardType? BuiltInType)?> GetProjectAndTypeAsync(long cardId);
        Task<CardDto?> GetDtoAsync(long id);
        /// <summary>Ref lookup ("LAND-1"): project key (case-insensitive) + number.</summary>
        Task<CardDto?> GetDtoByRefAsync(string projectKey, int number);
        Task<CardDto?> MoveAsync(long id, MoveCardDto move);
        Task<CardDto?> ReorderAsync(long id, ReorderCardDto dto);
        Task<CardDto?> ScheduleAsync(long id, ScheduleCardDto dto);
        Task<IReadOnlyList<CardDto>> SearchAsync(long projectId, string term, long? typeId, int limit);
        Task<IReadOnlyList<CardDto>> SearchAcrossAsync(IReadOnlyCollection<long> projectIds, string term, long? typeId, int limit);
        /// <summary>Advanced search (filters + sort + paging) over a pre-resolved project scope.</summary>
        Task<QueryCardsResultDto> QueryAsync(Repositories.Interfaces.CardQuery query);
        Task<CardDto?> SetFlagsAsync(long id, FlagCardDto dto);
        Task<CardDto?> UpdateAsync(long id, UpdateCardDto dto);
    }
}