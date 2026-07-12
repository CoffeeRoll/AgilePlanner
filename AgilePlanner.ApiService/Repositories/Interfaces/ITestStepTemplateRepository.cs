using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface ITestStepTemplateRepository
    {
        Task<TestStepTemplate?> GetByIdAsync(long id);
        Task<IReadOnlyList<TestStepTemplate>> GetByProjectAsync(long projectId);
        Task<int> GetMaxNumberAsync(long projectId);
        Task<TestStepTemplate> AddAsync(TestStepTemplate template);
        Task<TestStepTemplate> UpdateAsync(TestStepTemplate template);
        Task<bool> DeleteAsync(long id);
    }
}
