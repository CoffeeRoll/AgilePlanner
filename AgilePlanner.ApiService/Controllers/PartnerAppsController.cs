using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Services;
using AgilePlanner.Dtos.Account;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// The partner-apps menu: the waffle beside the product name.
/// </summary>
/// <remarks>
/// Two audiences, as with banners. Every signed-in user reads <c>GET /</c> to draw the menu, and
/// gets only the entries that are switched on and currently have somewhere to go. The
/// administration routes return everything, including the entries that cannot be shown and the
/// reason, and are system-admin only, since every user on the instance sees the same menu.
/// </remarks>
[ApiController]
[Authorize]
[Route("api/v1/partner-apps")]
public class PartnerAppsController(PartnerAppsStore store) : PlannerControllerBase
{
    /// <summary>
    /// The menu as a reader should see it.
    /// </summary>
    /// <remarks>
    /// Open to every signed-in user, and it discloses nothing a gate would protect: these are the
    /// addresses of the apps this deployment is wired to, which anybody who uses them already
    /// knows. Making them easy to find is what the menu is for.
    /// </remarks>
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct) =>
        Ok(await store.ReadVisibleAsync(ct));

    /// <summary>
    /// Every entry, with the ones that cannot be shown explained, plus the deployment apps
    /// available to point at.
    /// </summary>
    [HttpGet("admin")]
    public async Task<IActionResult> GetForAdmin(CancellationToken ct)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        return Ok(new PartnerAppsAdminDto
        {
            Apps = await store.ReadAsync(ct),
            AvailableProviders = [.. store.AvailableProviders()],
        });
    }

    /// <summary>
    /// Replaces the whole menu, in the order given.
    /// </summary>
    /// <remarks>
    /// The whole list, because it is stored as one settings value and its order is the order of the
    /// array - there is nothing to address a single entry by. Two administrators saving at once
    /// would therefore have the later write win outright; for a short list of links changed rarely
    /// by system administrators that is a better trade than inventing ids to avoid it.
    /// </remarks>
    [HttpPut]
    public async Task<IActionResult> Save(SavePartnerAppsDto dto, CancellationToken ct)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        var error = await store.SaveAsync(dto, CurrentUser, ct);
        return error is not null ? Invalid(error) : NoContent();
    }
}
