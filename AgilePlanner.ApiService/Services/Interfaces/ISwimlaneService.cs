using AgilePlanner.Dtos.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface ISwimlaneService
    {
        Task<SwimlaneDto> AddAsync(CreateSwimlaneDto dto);
        Task<bool> DeleteAsync(long id);
        Task<IReadOnlyList<SwimlaneDto>> GetByBoardAsync(long boardId);
        Task<SwimlaneDto?> GetDtoAsync(long id);
        Task<SwimlaneDto?> UpdateAsync(long id, UpdateSwimlaneDto dto);
    }
}