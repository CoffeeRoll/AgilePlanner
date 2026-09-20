using Microsoft.AspNetCore.Builder;

namespace AgilePlanner.ApiService.Resources;

public static class AuditAttributionMiddlewareExtensions
{
    /// <summary>
    /// Must run AFTER authentication (the principal has to exist) and BEFORE anything that
    /// writes.
    /// </summary>
    public static IApplicationBuilder UseAuditAttribution(this IApplicationBuilder app)
        => app.UseMiddleware<AuditAttributionMiddleware>();
}
