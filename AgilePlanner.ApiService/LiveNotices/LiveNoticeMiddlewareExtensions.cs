using Microsoft.AspNetCore.Builder;

namespace AgilePlanner.ApiService.LiveNotices;

public static class LiveNoticeMiddlewareExtensions
{
    /// <summary>
    /// Must run BEFORE anything that writes, so every notice a request raises is held.
    /// </summary>
    public static IApplicationBuilder UseLiveNotices(this IApplicationBuilder app)
        => app.UseMiddleware<LiveNoticeMiddleware>();
}
