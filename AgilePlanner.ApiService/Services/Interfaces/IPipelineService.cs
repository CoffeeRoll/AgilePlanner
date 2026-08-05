using AgilePlanner.Dtos.Planner;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface IPipelineService
    {
        Task<long?> GetProjectIdAsync(long id);
        Task<PipelineDto?> GetDtoAsync(long id);
        Task<IReadOnlyList<PipelineDto>> GetByProjectAsync(long projectId, CancellationToken ct = default);
        Task<PipelineDto> AddAsync(CreatePipelineDto dto, string createdBy);
        Task<PipelineDto?> UpdateAsync(long id, UpdatePipelineDto dto);

        /// <summary>Records the browser URL of the pipeline's OWN provisioned CI job (set once,
        /// on its first run) so its status and "Open in CI" resolve per-pipeline.</summary>
        Task SetJobUrlAsync(long id, string jobUrl);

        Task<bool> DeleteAsync(long id);
    }
}
