using AgilePlanner.Dtos.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface IStageTemplateService
    {
        Task<long?> GetProjectIdAsync(long id);
        Task<IReadOnlyList<StageTemplateDto>> GetByProjectAsync(long projectId);
        Task<StageTemplateDto> AddAsync(CreateStageTemplateDto dto, string createdBy);
        Task<StageTemplateDto?> UpdateAsync(long id, UpdateStageTemplateDto dto);
        Task<bool> DeleteAsync(long id);
    }
}
