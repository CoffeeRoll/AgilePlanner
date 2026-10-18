using AgilePlanner.ApiService.Errors;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.PluginSdk;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Interfaces
{
    /// <summary>
    /// Saving returns the banner or the reason it was refused, rather than throwing: a bad
    /// colour or link is an ordinary thing for a client to send, not an exceptional one.
    /// </summary>
    /// <remarks>
    /// A null projectId means the instance-wide scope throughout. Every method takes it, because
    /// the caller is authorized for a SCOPE rather than for a banner id: a project admin who
    /// reaches their own route with a system banner's id has to be refused, and that can only be
    /// checked where the scope is known.
    /// </remarks>
    public interface IBannerService
    {
        Task<IReadOnlyList<BannerDto>> GetInScopeAsync(long? projectId);
        Task<IReadOnlyList<BannerDto>> GetVisibleAsync(long? projectId);
        Task<(BannerDto? Banner, ApiError? Error)> CreateAsync(long? projectId, SaveBannerDto dto, string author);
        Task<(BannerDto? Banner, ApiError? Error, bool NotFound)> UpdateAsync(
            long? projectId, long id, SaveBannerDto dto, string author);
        Task<bool> DeleteAsync(long? projectId, long id);
        Task<bool> ReorderAsync(long? projectId, IReadOnlyList<long> ids);
    }
}
