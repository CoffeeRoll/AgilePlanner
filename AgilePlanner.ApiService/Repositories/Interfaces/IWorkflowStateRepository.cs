using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface IWorkflowStateRepository
    {
        Task<WorkflowState> AddAsync(WorkflowState state);
        Task AddRangeAsync(IEnumerable<WorkflowState> states);
        Task<WorkflowState?> GetByIdAsync(long id);
        Task<IReadOnlyList<WorkflowState>> GetForWorkflowAsync(long projectId, CardType cardType);
        Task RemoveAsync(WorkflowState state);
    }
}