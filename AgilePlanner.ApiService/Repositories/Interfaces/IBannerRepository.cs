using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface IBannerRepository
    {
        Task<Banner> AddAsync(Banner banner);
        Task<Banner> UpdateAsync(Banner banner);
        Task<bool> DeleteAsync(long id);
        Task<Banner?> GetByIdAsync(long id);
        Task<IReadOnlyList<Banner>> GetAllAsync();
        Task<IReadOnlyList<Banner>> GetActiveAsync();
        Task<IReadOnlyList<long>> GetDismissedIdsAsync(Guid userId);
        Task<bool> DismissAsync(long bannerId, Guid userId);
        Task<int> NextSortOrderAsync();
        Task<bool> ReorderAsync(IReadOnlyList<long> ids);
    }
}
