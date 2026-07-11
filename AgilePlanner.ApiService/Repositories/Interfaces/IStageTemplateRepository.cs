using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface IStageTemplateRepository
    {
        Task<PipelineStageTemplate?> GetByIdAsync(long id);
        Task<IReadOnlyList<PipelineStageTemplate>> GetByProjectAsync(long projectId);
        Task<int> GetMaxNumberAsync(long projectId);
        Task<PipelineStageTemplate> AddAsync(PipelineStageTemplate template);
        Task<PipelineStageTemplate> UpdateAsync(PipelineStageTemplate template);
        Task<bool> DeleteAsync(long id);
    }
}
