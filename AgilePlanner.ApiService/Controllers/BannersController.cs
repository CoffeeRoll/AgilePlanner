using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Services;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.PluginSdk;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// Instance-wide notices shown beneath the navigation bar, and the read that serves the strip.
/// </summary>
/// <remarks>
/// Two audiences on one resource, which is why the routes split the way they do. Every signed-in
/// user reads <c>GET /visible</c> on page load; the administration routes return and accept
/// everything and are gated on the system-admin role, exactly like the other System settings tabs.
/// <para>
/// Project-scoped banners live on <see cref="ProjectBannersController"/>, under the project they
/// belong to. The administration routes here deliberately see only the instance-wide ones: a
/// system settings page listing every project's notices would be a different feature, and mixing
/// them would let a reorder here renumber a project's banners.
/// </para>
/// </remarks>
[ApiController]
[Authorize]
[Route("api/v1/banners")]
public class BannersController(IBannerService svc, IProjectMemberService members) : PlannerControllerBase
{
    /// <summary>
    /// The banners eligible to be shown: the instance-wide ones, plus the given project's.
    /// </summary>
    /// <remarks>
    /// <paramref name="projectId"/> is the project the reader is LOOKING AT, not one they belong
    /// to. A project's notices appear only while that project is in view, so somebody in several
    /// projects does not accumulate a strip of everybody's announcements on the dashboard.
    /// <para>
    /// ACCESS IS CHECKED rather than assumed. Without it, passing any project id would disclose
    /// that project's notices to anybody signed in. An id the caller cannot reach is ignored
    /// rather than refused, which answers the same way for "no such project" and "not yours" and
    /// still returns the instance-wide banners the page needs.
    /// </para>
    /// <para>
    /// Dismissals are applied in the browser, not here: they are per-browser reading state, so
    /// there is nothing for the server to filter by.
    /// </para>
    /// </remarks>
    [HttpGet("visible")]
    public async Task<IActionResult> GetVisible([FromQuery] long? projectId)
    {
        var scope = projectId is not null && await members.CanAccessAsync(projectId.Value, User)
            ? projectId
            : null;
        return Ok(await svc.GetVisibleAsync(scope));
    }

    /// <summary>
    /// Every instance-wide banner, active or not, for the administration list.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        return Ok(await svc.GetInScopeAsync(null));
    }

    [HttpPost]
    public async Task<IActionResult> Create(SaveBannerDto dto)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        var (banner, error) = await svc.CreateAsync(null, dto, CurrentUser);
        return error is not null ? Invalid(error) : Ok(banner);
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, SaveBannerDto dto)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        var (banner, error, notFound) = await svc.UpdateAsync(null, id, dto, CurrentUser);
        if (notFound)
        {
            return NotFound();
        }
        return error is not null ? Invalid(error) : Ok(banner);
    }

    /// <summary>
    /// Sets the order of the instance-wide banners from a list of ids, first to last.
    /// </summary>
    /// <remarks>
    /// The whole list rather than one moved banner: that is what a drag produces, and it states
    /// the resulting order outright instead of asking the server to infer it from what the client
    /// happened to be looking at.
    /// </remarks>
    [HttpPut("order")]
    public async Task<IActionResult> Reorder(ReorderBannersDto dto)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        var error = BannerOrder.Validate(dto);
        if (error is not null)
        {
            return Invalid(error);
        }
        await svc.ReorderAsync(null, dto.Ids);
        return NoContent();
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        return await svc.DeleteAsync(null, id) ? NoContent() : NotFound();
    }
}

/// <summary>
/// The checks a reorder request has to pass, shared by both scopes so neither can drift.
/// </summary>
internal static class BannerOrder
{
    internal static ApiError? Validate(ReorderBannersDto dto)
    {
        if (dto.Ids is null || dto.Ids.Count == 0)
        {
            return BannerErrors.EmptyOrder();
        }
        if (dto.Ids.Distinct().Count() != dto.Ids.Count)
        {
            return BannerErrors.RepeatedInOrder();
        }
        return null;
    }
}
