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
        Task<CardDto?> AssignToProgramEpicAsync(long id, long? programEpicId);
        Task<CardDto?> AssignToSprintAsync(long id, long? sprintId);
        Task<CardDto?> AssignToUserAsync(long id, Guid? userId);
        Task<bool> DeleteAsync(long id);
        Task<IReadOnlyList<CardDto>> GetAssignedToAsync(Guid userId, IReadOnlyCollection<long> projectIds);
        Task<IReadOnlyList<CardDto>> GetBacklogAsync(long projectId);
        Task<IReadOnlyList<CardDto>> GetByBoardAsync(long boardId);
        Task<IReadOnlyList<CardDto>> GetByProjectAsync(long projectId);
        Task<IReadOnlyList<CardDto>> GetBySprintAsync(long sprintId);
        Task<long?> GetProjectIdAsync(long cardId);
        /// <summary>The card's project id and type only — for permission gates, which don't
        /// need the enriched DTO.</summary>
        Task<(long ProjectId, CardType Type)?> GetProjectAndTypeAsync(long cardId);
        Task<CardDto?> GetDtoAsync(long id);
        Task<CardDto?> MoveAsync(long id, MoveCardDto move);
        Task<CardDto?> ReorderAsync(long id, ReorderCardDto dto);
        Task<CardDto?> ScheduleAsync(long id, ScheduleCardDto dto);
        Task<IReadOnlyList<CardDto>> SearchAsync(long projectId, string term, CardType? type, int limit);
        Task<IReadOnlyList<CardDto>> SearchAcrossAsync(IReadOnlyCollection<long> projectIds, string term, CardType? type, int limit);
        Task<CardDto?> SetFlagsAsync(long id, FlagCardDto dto);
        Task<CardDto?> UpdateAsync(long id, UpdateCardDto dto);
    }
}