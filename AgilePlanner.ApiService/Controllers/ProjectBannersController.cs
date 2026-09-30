using AgilePlanner.ApiService.Services;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// One project's banners, managed from its own settings page (AP-24).
/// </summary>
/// <remarks>
/// A separate controller under the project rather than a scope parameter on
/// <see cref="BannersController"/>, following the same shape as card types: the project id is part
/// of the path, so every action here is about one project and none of them can forget to say which.
/// <para>
/// There is no read route. The strip gets project banners from <c>GET /banners/visible</c> with the
/// project it is looking at, because a reader needs the instance-wide ones in the same response
/// and in the right order. This controller is administration only.
/// </para>
/// </remarks>
[ApiController]
[Authorize]
[Route("api/v1/projects/{projectId:long}/banners")]
public class ProjectBannersController(IBannerService svc, IProjectMemberService members)
    : PlannerControllerBase
{
    /// <summary>
    /// Whether the caller may manage this project's banners.
    /// </summary>
    /// <remarks>
    /// A project admin, or a system administrator.
    /// <para>
    /// Written as a disjunction here rather than by widening <c>IsAdminAsync</c>, which would
    /// silently grant system administrators project-admin rights over card types, members and
    /// everything else that calls it. That may well be desirable, but it is a separate decision
    /// and not one to make as a side effect of adding banners.
    /// </para>
    /// <para>
    /// System administrators are included because they already administer the deployment, and a
    /// project whose last admin has left would otherwise have banners nobody alive can correct or
    /// remove.
    /// </para>
    /// </remarks>
    private async Task<bool> CanManageAsync(long projectId) =>
        SystemAdmin.IsSystemAdmin(User) || await members.IsAdminAsync(projectId, User);

    [HttpGet]
    public async Task<IActionResult> GetAll(long projectId)
    {
        if (!await CanManageAsync(projectId))
        {
            return Forbid();
        }
        return Ok(await svc.GetInScopeAsync(projectId));
    }

    [HttpPost]
    public async Task<IActionResult> Create(long projectId, SaveBannerDto dto)
    {
        if (!await CanManageAsync(projectId))
        {
            return Forbid();
        }
        var (banner, error) = await svc.CreateAsync(projectId, dto, CurrentUser);
        return error is not null ? Invalid(error) : Ok(banner);
    }

    /// <summary>
    /// Saves one of this project's banners.
    /// </summary>
    /// <remarks>
    /// The service refuses an id outside this project, which is the check that stops a project
    /// admin editing a system banner or another project's by reaching their own route with its id.
    /// It answers "not found" rather than "forbidden", because from inside this scope it is not
    /// there, and the alternative confirms which ids exist elsewhere.
    /// </remarks>
    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long projectId, long id, SaveBannerDto dto)
    {
        if (!await CanManageAsync(projectId))
        {
            return Forbid();
        }
        var (banner, error, notFound) = await svc.UpdateAsync(projectId, id, dto, CurrentUser);
        if (notFound)
        {
            return NotFound();
        }
        return error is not null ? Invalid(error) : Ok(banner);
    }

    [HttpPut("order")]
    public async Task<IActionResult> Reorder(long projectId, ReorderBannersDto dto)
    {
        if (!await CanManageAsync(projectId))
        {
            return Forbid();
        }
        var error = BannerOrder.Validate(dto);
        if (error is not null)
        {
            return Invalid(error);
        }
        await svc.ReorderAsync(projectId, dto.Ids);
        return NoContent();
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long projectId, long id)
    {
        if (!await CanManageAsync(projectId))
        {
            return Forbid();
        }
        return await svc.DeleteAsync(projectId, id) ? NoContent() : NotFound();
    }
}
