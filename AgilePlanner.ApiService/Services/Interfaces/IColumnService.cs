using AgilePlanner.Dtos.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface IColumnService
    {
        Task<BoardColumnDto> AddAsync(CreateBoardColumnDto dto);
        Task<bool> DeleteAsync(long id);
        Task<IReadOnlyList<BoardColumnDto>> GetByBoardAsync(long boardId);
        Task<BoardColumnDto?> GetDtoAsync(long id);
        Task<BoardColumnDto?> UpdateAsync(long id, UpdateBoardColumnDto dto);
    }
}