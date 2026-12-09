using AgilePlanner.Dtos.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface ISprintService
    {
        Task<SprintDto?> ActivateAsync(long id);
        Task<SprintDto> AddAsync(CreateSprintDto dto, string createdBy);
        Task<IReadOnlyList<SprintDto>> AddManyAsync(IReadOnlyList<CreateSprintDto> dtos, string createdBy);
        Task<SprintDto?> CompleteAsync(long id);
        Task<bool> DeleteAsync(long id);
        Task<SprintDto?> GetActiveAsync(long projectId);
        Task<IReadOnlyList<SprintDto>> GetByProjectAsync(long projectId);
        Task<SprintDto?> GetDtoAsync(long id);
        /// <summary>
        /// Scope changes recorded while the sprint was active, oldest first.
        /// </summary>
        Task<IReadOnlyList<SprintScopeEventDto>> GetScopeEventsAsync(long sprintId);
        Task<SprintDto?> UpdateAsync(long id, UpdateSprintDto dto);
    }
}