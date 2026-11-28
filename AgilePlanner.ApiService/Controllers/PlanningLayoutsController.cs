using AgilePlanner.ApiService.Services;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// Saved planning-page layouts. Anyone with access to a project sees their own layouts there and
/// the ones shared with it. A personal layout is its owner's to change; a shared one is the
/// project's admins', and only they share or stop sharing.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1")]
public class PlanningLayoutsController(
    PlanningLayoutService svc,
    IProjectMemberService members) : PlannerControllerBase
{
    [HttpGet("projects/{projectId:long}/planning-layouts")]
    public async Task<IActionResult> List(long projectId)
    {
        if (!await members.CanAccessAsync(projectId, User) || await members.ResolveUserIdAsync(User) is not Guid userId)
        {
            return Forbid();
        }
        return Ok(await svc.ListAsync(userId, projectId));
    }

    [HttpPost("projects/{projectId:long}/planning-layouts")]
    public async Task<IActionResult> Create(long projectId, SavePlanningLayoutDto dto)
    {
        if (!await members.CanAccessAsync(projectId, User) || await members.ResolveUserIdAsync(User) is not Guid userId)
        {
            return Forbid();
        }
        if (dto.Shared && !await members.IsAdminAsync(projectId, User))
        {
            return Forbid();
        }
        return Ok(await svc.CreateAsync(userId, projectId, dto));
    }

    [HttpPut("planning-layouts/{id:long}")]
    public async Task<IActionResult> Update(long id, SavePlanningLayoutDto dto)
    {
        var (layout, userId, refused) = await MayChangeAsync(id);
        return refused ?? Ok(await svc.UpdateAsync(userId, layout!, dto));
    }

    /// <summary>
    /// Shares a layout with a project, or makes it personal again: a project admin's call, on the
    /// project it is shared with and the one it is being shared with.
    /// </summary>
    [HttpPut("planning-layouts/{id:long}/share")]
    public async Task<IActionResult> Share(long id, SharePlanningLayoutDto dto)
    {
        var (layout, userId, refused) = await MayChangeAsync(id);
        if (refused is not null)
        {
            return refused;
        }
        if (dto.ProjectId is long target && !await members.IsAdminAsync(target, User))
        {
            return Forbid();
        }
        return Ok(await svc.ShareAsync(userId, layout!, dto.ProjectId));
    }

    [HttpDelete("planning-layouts/{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        var (layout, _, refused) = await MayChangeAsync(id);
        if (refused is not null)
        {
            return refused;
        }
        await svc.DeleteAsync(layout!);
        return NoContent();
    }

    /// <summary>
    /// The layout, when the caller may change it: theirs while personal, or one shared with a
    /// project they administer. Otherwise the refusal.
    /// </summary>
    private async Task<(PlanningLayout? Layout, Guid UserId, IActionResult? Refused)> MayChangeAsync(long id)
    {
        if (await members.ResolveUserIdAsync(User) is not Guid userId)
        {
            return (null, Guid.Empty, Forbid());
        }
        var layout = await svc.FindAsync(id);
        if (layout is null)
        {
            return (null, userId, NotFound());
        }
        var may = layout.ProjectId is long projectId
            ? await members.IsAdminAsync(projectId, User)
            : layout.OwnerUserId == userId;
        // Someone else's personal layout is not there for them, so it reads as not found.
        return may ? (layout, userId, null) : (null, userId, layout.ProjectId is null ? NotFound() : Forbid());
    }
}
