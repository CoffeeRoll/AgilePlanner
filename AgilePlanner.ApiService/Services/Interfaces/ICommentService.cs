using AgilePlanner.Dtos.Planner;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    public interface ICommentService
    {
        Task<CardCommentDto> AddAsync(CreateCommentDto dto, string createdBy);
        Task<bool> DeleteAsync(long id);
        Task<IReadOnlyList<CardCommentDto>> GetByCardAsync(long cardId);
        Task<long?> GetCardIdAsync(long commentId);
    }
}