using AgilePlanner.Dtos.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface IPipelineService
    {
        Task<long?> GetProjectIdAsync(long id);
        Task<PipelineDto?> GetDtoAsync(long id);
        Task<IReadOnlyList<PipelineDto>> GetByProjectAsync(long projectId);
        Task<PipelineDto> AddAsync(CreatePipelineDto dto, string createdBy);
        Task<PipelineDto?> UpdateAsync(long id, UpdatePipelineDto dto);
        Task<bool> DeleteAsync(long id);
    }
}
