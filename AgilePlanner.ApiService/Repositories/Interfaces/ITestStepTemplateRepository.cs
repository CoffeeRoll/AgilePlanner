using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface ITestStepTemplateRepository
    {
        Task<TestStepTemplate?> GetByIdAsync(long id);
        Task<IReadOnlyList<TestStepTemplate>> GetByProjectAsync(long projectId);
        /// <summary>
        /// Saves a new step set, giving it the next number in its project.
        /// </summary>
        Task AddNumberedAsync(TestStepTemplate template);
        Task<TestStepTemplate> UpdateAsync(TestStepTemplate template);
        Task<bool> DeleteAsync(long id);
    }
}
