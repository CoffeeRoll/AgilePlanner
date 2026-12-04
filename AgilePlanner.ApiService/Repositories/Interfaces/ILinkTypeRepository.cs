using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Repositories.Interfaces
{
    public interface ILinkTypeRepository
    {
        Task<LinkType> AddAsync(LinkType type);
        Task<bool> DeleteAsync(long id);
        Task<IReadOnlyList<LinkType>> GetAllAsync();
        Task<LinkType?> GetByIdAsync(long id);
        Task<LinkType> UpdateAsync(LinkType type);
    }
}