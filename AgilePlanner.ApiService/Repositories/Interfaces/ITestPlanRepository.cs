using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    /// <summary>
    /// A plan step's plan + reusable-set reference, without the image payload - for
    /// cheap browse-list enrichment (effective step counts, set usage).
    /// </summary>
    public record TestPlanStepRef(long TestPlanId, long? TestStepTemplateId);

    public interface ITestPlanRepository
    {
        Task<TestPlan?> GetByIdAsync(long id);
        Task<TestPlan?> GetByNumberAsync(long projectId, int number);
        Task<IReadOnlyList<TestPlan>> GetByProjectAsync(long projectId);
        /// <summary>
        /// Saves a new test plan, giving it the next number in its project.
        /// </summary>
        Task AddNumberedAsync(TestPlan plan);
        Task<TestPlan> UpdateAsync(TestPlan plan);
        Task<bool> DeleteAsync(long id);

        /// <summary>
        /// The plan's steps in position order.
        /// </summary>
        Task<IReadOnlyList<TestPlanStep>> GetStepsAsync(long testPlanId);

        /// <summary>
        /// Lightweight (plan, set-ref) pairs across many plans - for list enrichment,
        /// without loading the step images.
        /// </summary>
        Task<IReadOnlyList<TestPlanStepRef>> GetStepRefsForPlansAsync(IReadOnlyCollection<long> planIds);

        /// <summary>
        /// Per reusable-set id, the count of DISTINCT non-deleted plans in the project
        /// that reference it (the set's "used by N plans").
        /// </summary>
        Task<IReadOnlyDictionary<long, int>> GetTemplateReferenceCountsAsync(long projectId);

        /// <summary>
        /// Reconciles the plan's steps against the desired ordered list: matching
        /// ids are updated, absent ids removed, id-less entries added. Positions follow the
        /// list order.
        /// </summary>
        Task<IReadOnlyList<TestPlanStep>> ReplaceStepsAsync(long testPlanId, IReadOnlyList<TestPlanStep> desired);
    }
}
