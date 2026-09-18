using AgilePlanner.Dtos.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface ITestPlanService
    {
        Task<long?> GetProjectIdAsync(long id);
        Task<TestPlanDto?> GetDtoAsync(long id);
        Task<IReadOnlyList<TestPlanDto>> GetByProjectAsync(long projectId);
        Task<TestPlanDto> AddAsync(CreateTestPlanDto dto, string createdBy);
        Task<TestPlanDto?> UpdateAsync(long id, UpdateTestPlanDto dto);
        Task<IReadOnlyList<TestPlanStepDto>> SaveStepsAsync(long id, SaveTestPlanStepsDto dto);

        /// <summary>
        /// The plan's steps flattened for a run: inline as-is, references expanded to
        /// the set's current steps.
        /// </summary>
        Task<IReadOnlyList<TestPlanStepDto>> GetEffectiveStepsAsync(long planId);
        Task<bool> DeleteAsync(long id);
    }
}
