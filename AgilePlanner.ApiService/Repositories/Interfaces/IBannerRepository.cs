using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    /// <summary>
    /// A null projectId means the instance-wide scope throughout. Every read and write names its
    /// scope, so a query cannot span both by omission.
    /// </summary>
    public interface IBannerRepository
    {
        Task<Banner> AddAsync(Banner banner);
        Task<Banner> UpdateAsync(Banner banner);
        Task<bool> DeleteAsync(long id);
        Task<Banner?> GetByIdAsync(long id);
        Task<IReadOnlyList<Banner>> GetInScopeAsync(long? projectId);
        Task<IReadOnlyList<Banner>> GetActiveForAsync(long? projectId);
        Task<int> NextSortOrderAsync(long? projectId);
        Task<bool> ReorderAsync(long? projectId, IReadOnlyList<long> ids);
    }
}
