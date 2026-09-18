using AgilePlanner.DataAccess.PlannerContext.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using System.Threading.Tasks;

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
