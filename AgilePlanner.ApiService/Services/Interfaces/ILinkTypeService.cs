using AgilePlanner.Dtos.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface ILinkTypeService
    {
        Task<LinkTypeDto> AddAsync(CreateLinkTypeDto dto);
        Task<bool> DeleteAsync(long id);
        Task<bool> ExistsAsync(long id);
        Task<IReadOnlyList<LinkTypeDto>> GetAllAsync();
        Task<LinkTypeDto?> GetDtoAsync(long id);
        Task<LinkTypeDto?> UpdateAsync(long id, UpdateLinkTypeDto dto);

        /// <summary>
        /// The ids of the types whose links mean the source finishes first.
        /// </summary>
        Task<IReadOnlySet<long>> GetOrderTypeIdsAsync();
    }
}