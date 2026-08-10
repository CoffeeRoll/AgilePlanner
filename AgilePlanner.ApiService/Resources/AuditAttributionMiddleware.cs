using AgilePlanner.DataAccess.PlannerContext.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Resources;

/// <summary>
/// Stamps each request's user onto the request-scoped <see cref="ApplicationDbContext"/>, so every
/// row the request writes is attributed to the person who caused it.
/// </summary>
/// <remarks>
/// Done once, centrally, rather than per controller: attribution that each endpoint has to remember
/// is attribution that will be missing somewhere. Anonymous or unauthenticated requests fall through
/// to <see cref="AuditActor.System"/> - the context's default - rather than guessing.
/// </remarks>
public sealed class AuditAttributionMiddleware(RequestDelegate _next)
{
    public async Task InvokeAsync(HttpContext context, ApplicationDbContext db)
    {
        var name = context.User?.Identity?.Name
            ?? context.User?.FindFirst("preferred_username")?.Value;

        if (!string.IsNullOrWhiteSpace(name))
        {
            db.AuditActor = AuditActor.User(name);
        }

        await _next(context);
    }
}
