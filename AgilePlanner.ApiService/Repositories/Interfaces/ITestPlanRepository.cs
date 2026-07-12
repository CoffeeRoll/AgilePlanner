using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface ITestPlanRepository
    {
        Task<TestPlan?> GetByIdAsync(long id);
        Task<TestPlan?> GetByNumberAsync(long projectId, int number);
        Task<IReadOnlyList<TestPlan>> GetByProjectAsync(long projectId);
        Task<int> GetMaxNumberAsync(long projectId);
        Task<TestPlan> AddAsync(TestPlan plan);
        Task<TestPlan> UpdateAsync(TestPlan plan);
        Task<bool> DeleteAsync(long id);

        /// <summary>The plan's steps in position order.</summary>
        Task<IReadOnlyList<TestPlanStep>> GetStepsAsync(long testPlanId);

        /// <summary>Reconciles the plan's steps against the desired ordered list: matching
        /// ids are updated, absent ids removed, id-less entries added. Positions follow the
        /// list order.</summary>
        Task<IReadOnlyList<TestPlanStep>> ReplaceStepsAsync(long testPlanId, IReadOnlyList<TestPlanStep> desired);
    }
}
