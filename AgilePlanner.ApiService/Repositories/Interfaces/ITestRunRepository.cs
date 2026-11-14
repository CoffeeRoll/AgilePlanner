using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface ITestRunRepository
    {
        Task<TestRun?> GetByIdAsync(long id, bool includeSteps = false);
        Task<TestRun?> GetByNumberAsync(long projectId, int number);
        Task<IReadOnlyList<TestRun>> GetByPlanAsync(long testPlanId);
        Task<IReadOnlyList<TestRun>> GetByProjectAsync(long projectId);
        /// <summary>
        /// Saves a new test run, giving it the next number in its project.
        /// </summary>
        Task AddNumberedAsync(TestRun run);
        Task<TestRun> UpdateAsync(TestRun run);
        Task<TestRunStep?> GetStepByIdAsync(long stepId);
        Task<TestRunStep> UpdateStepAsync(TestRunStep step);
        Task<bool> DeleteAsync(long id);
    }
}
