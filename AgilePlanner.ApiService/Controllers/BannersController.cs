using AgilePlanner.ApiService.Services;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// System-wide notices shown beneath the navigation bar.
/// </summary>
/// <remarks>
/// Two audiences on one resource, which is why the routes split the way they do. Every signed-in
/// user reads <c>GET /visible</c> on page load and it returns only what they should see; the
/// administration routes return and accept everything, and are gated on the system-admin role
/// exactly like the other System settings tabs.
/// </remarks>
[ApiController]
[Authorize]
[Route("api/v1/banners")]
public class BannersController(IBannerService svc) : PlannerControllerBase
{
    /// <summary>
    /// The banners eligible to be shown: active, in display order.
    /// </summary>
    /// <remarks>
    /// Dismissals are applied in the browser, not here. They are per-browser reading state, so
    /// there is nothing for the server to filter by.
    /// </remarks>
    [HttpGet("visible")]
    public async Task<IActionResult> GetVisible() => Ok(await svc.GetVisibleAsync());

    /// <summary>
    /// Every banner, active or not, for the administration list.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        return Ok(await svc.GetAllAsync());
    }

    [HttpPost]
    public async Task<IActionResult> Create(SaveBannerDto dto)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        var (banner, error) = await svc.CreateAsync(dto, CurrentUser);
        return error is not null ? Invalid(error) : Ok(banner);
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, SaveBannerDto dto)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        var (banner, error, notFound) = await svc.UpdateAsync(id, dto, CurrentUser);
        if (notFound)
        {
            return NotFound();
        }
        return error is not null ? Invalid(error) : Ok(banner);
    }

    /// <summary>
    /// Sets the order of the strip from a list of ids, first to last.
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
        if (dto.Ids is null || dto.Ids.Count == 0)
        {
            return Invalid("An order needs at least one banner.");
        }
        if (dto.Ids.Distinct().Count() != dto.Ids.Count)
        {
            return Invalid("The same banner appears more than once in the order.");
        }
        await svc.ReorderAsync(dto.Ids);
        return NoContent();
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        return await svc.DeleteAsync(id) ? NoContent() : NotFound();
    }
}
