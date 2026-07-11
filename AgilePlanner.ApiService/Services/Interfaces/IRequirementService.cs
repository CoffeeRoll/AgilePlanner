using AgilePlanner.Dtos.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface IRequirementService
    {
        Task<long?> GetProjectIdAsync(long id);
        Task<RequirementDto?> GetDtoAsync(long id);
        Task<IReadOnlyList<RequirementDto>> GetByProjectAsync(long projectId);
        Task<RequirementDto> AddAsync(CreateRequirementDto dto, string createdBy);
        Task<RequirementDto?> UpdateAsync(long id, UpdateRequirementDto dto);
        Task<bool> DeleteAsync(long id);
    }
}
