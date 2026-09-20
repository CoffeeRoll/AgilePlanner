using AgilePlanner.Dtos.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface IWorkflowService
    {
        Task<WorkflowStateDto?> AddAsync(long projectId, CreateWorkflowStateDto dto);
        Task<bool> DeleteAsync(long projectId, long stateId);
        Task<IReadOnlyList<WorkflowStateDto>> ListAsync(long projectId, long cardTypeId);
    }
}