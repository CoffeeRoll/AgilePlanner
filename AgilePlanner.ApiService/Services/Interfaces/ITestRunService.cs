using AgilePlanner.Dtos.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface ITestRunService
    {
        Task<long?> GetProjectIdAsync(long runId);
        Task<long?> GetProjectIdForStepAsync(long stepId);
        Task<TestRunDto?> GetDtoAsync(long runId);
        Task<IReadOnlyList<TestRunDto>> GetByPlanAsync(long testPlanId);
        Task<IReadOnlyList<TestRunDto>> GetByProjectAsync(long projectId);

        /// <summary>Starts a run: snapshots the plan's current steps (all "pending"). Null
        /// when the plan doesn't exist.</summary>
        Task<TestRunDto?> StartAsync(long testPlanId, string createdBy);

        Task<TestRunDto?> UpdateAsync(long runId, UpdateTestRunDto dto);
        Task<TestRunStepDto?> UpdateStepAsync(long stepId, UpdateTestRunStepDto dto);
        Task<bool> DeleteAsync(long runId);
    }
}
