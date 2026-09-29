using AgilePlanner.Dtos.Planner;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    /// <summary>
    /// Saving returns the banner or the reason it was refused, rather than throwing: a bad
    /// colour or link is an ordinary thing for a client to send, not an exceptional one.
    /// </summary>
    public interface IBannerService
    {
        Task<IReadOnlyList<BannerDto>> GetAllAsync();
        Task<IReadOnlyList<BannerDto>> GetVisibleAsync(Guid? userId);
        Task<(BannerDto? Banner, string? Error)> CreateAsync(SaveBannerDto dto, string author);
        Task<(BannerDto? Banner, string? Error, bool NotFound)> UpdateAsync(long id, SaveBannerDto dto, string author);
        Task<bool> DeleteAsync(long id);
        Task<bool> DismissAsync(long id, Guid userId);
        Task<bool> ReorderAsync(IReadOnlyList<long> ids);
    }
}
