using AgilePlanner.Dtos.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface IBoardService
    {
        Task<BoardDto> AddAsync(CreateBoardDto dto, string createdBy);
        Task<bool> DeleteAsync(long id);
        Task<IReadOnlyList<BoardDto>> GetByProjectAsync(long projectId);
        Task<BoardDto?> GetDtoAsync(long id);
        Task<BoardDto?> GetOrCreateForSprintAsync(long sprintId, string createdBy);
        Task<BoardDto?> UpdateAsync(long id, UpdateBoardDto dto);
    }
}