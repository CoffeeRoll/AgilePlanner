using AgilePlanner.ApiService.Services;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/projects")]
public class ProjectController(ProjectService svc, ProjectMemberService members) : ControllerBase
{
    private string CurrentUser =>
        User?.Identity?.Name
        ?? User?.FindFirst("preferred_username")?.Value
        ?? "system";

    // Projects the caller is a member of, plus public projects (viewable read-only:
    // MyRole is null on those).
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var userId = await members.ResolveUserIdAsync(User);
        if (userId is null)
        {
            return Ok(Array.Empty<ProjectDto>());
        }

        var ids = (await members.AccessibleProjectIdsAsync(userId.Value))
            .Union(await svc.PublicProjectIdsAsync())
            .ToList();
        var projects = (await svc.GetByIdsAsync(ids)).ToList();
        foreach (var p in projects)
        {
            p.MyRole = (int?)await members.GetRoleAsync(p.Id, userId.Value);
        }
        return Ok(projects);
    }

    [HttpGet("{id:long}")]
    public async Task<IActionResult> Get(long id)
    {
        var userId = await members.ResolveUserIdAsync(User);
        var role = userId is null ? null : await members.GetRoleAsync(id, userId.Value);

        var dto = await svc.GetDtoAsync(id);
        if (dto is null)
        {
            return NotFound();
        }
        // Non-members may view public projects read-only (MyRole stays null).
        if (role is null && !dto.IsPublic)
        {
            return Forbid();
        }
        dto.MyRole = (int?)role;
        return Ok(dto);
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateProjectDto dto)
    {
        var created = await svc.AddAsync(dto, CurrentUser);

        // The creator becomes the project's first admin.
        var userId = await members.ResolveUserIdAsync(User);
        if (userId is not null)
        {
            await members.EnsureCreatorAdminAsync(created.Id, userId.Value);
            created.MyRole = (int)DataAccess.PlannerContext.Entities.Planner.ProjectRole.Admin;
        }

        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, UpdateProjectDto dto)
    {
        if (!await members.IsAdminAsync(id, User))
        {
            return Forbid();
        }
        try
        {
            var updated = await svc.UpdateAsync(id, dto);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        if (!await members.IsAdminAsync(id, User))
        {
            return Forbid();
        }
        var deleted = await svc.DeleteAsync(id);
        return deleted ? NoContent() : NotFound();
    }

    // ---- Members ----
    [HttpGet("{id:long}/members")]
    public async Task<IActionResult> GetMembers(long id)
    {
        if (!await members.CanAccessAsync(id, User))
        {
            return Forbid();
        }
        return Ok(await members.ListAsync(id));
    }

    [HttpPost("{id:long}/members")]
    public async Task<IActionResult> AddMember(long id, AddProjectMemberDto dto)
    {
        if (!await members.IsAdminAsync(id, User))
        {
            return Forbid();
        }
        var added = await members.AddAsync(id, dto);
        return added is null ? NotFound("User not found") : Ok(added);
    }

    [HttpPut("{id:long}/members/{userId:guid}")]
    public async Task<IActionResult> UpdateMemberRole(long id, Guid userId, UpdateMemberRoleDto dto)
    {
        if (!await members.IsAdminAsync(id, User))
        {
            return Forbid();
        }
        var ok = await members.UpdateRoleAsync(id, userId, dto.Role);
        return ok ? NoContent() : BadRequest("Cannot change role (member not found or would leave the project without an admin).");
    }

    [HttpDelete("{id:long}/members/{userId:guid}")]
    public async Task<IActionResult> RemoveMember(long id, Guid userId)
    {
        if (!await members.IsAdminAsync(id, User))
        {
            return Forbid();
        }
        var ok = await members.RemoveAsync(id, userId);
        return ok ? NoContent() : BadRequest("Cannot remove member (not found or last admin).");
    }
}
