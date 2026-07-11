using AgilePlanner.Dtos.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface ISprintService
    {
        Task<SprintDto?> ActivateAsync(long id);
        Task<SprintDto> AddAsync(CreateSprintDto dto, string createdBy);
        Task<SprintDto?> CompleteAsync(long id);
        Task<bool> DeleteAsync(long id);
        Task<SprintDto?> GetActiveAsync(long projectId);
        Task<IReadOnlyList<SprintDto>> GetByProjectAsync(long projectId);
        Task<SprintDto?> GetDtoAsync(long id);
        Task<SprintDto?> UpdateAsync(long id, UpdateSprintDto dto);
    }
}