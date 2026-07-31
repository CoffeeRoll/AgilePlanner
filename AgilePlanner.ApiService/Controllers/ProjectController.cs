using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.PluginSdk;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/projects")]
public class ProjectController(
    IProjectService svc,
    IProjectMemberService members) : PlannerControllerBase
{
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
        var favorites = (await svc.FavoriteProjectIdsAsync(userId.Value)).ToHashSet();
        foreach (var p in projects)
        {
            p.MyRole = (int?)await members.GetRoleAsync(p.Id, userId.Value);
            p.IsFavorite = favorites.Contains(p.Id);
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
        dto.IsFavorite = userId is not null && (await svc.FavoriteProjectIdsAsync(userId.Value)).Contains(id);
        return Ok(dto);
    }

    // ---- Favorites ----
    // A personal star that pins the project to the top of the caller's dashboard. Gated on
    // read access, so you can only star what you can actually see — and a project that later
    // turns private drops the stars of everyone who loses access (see ProjectService).

    [HttpPut("{id:long}/favorite")]
    public Task<IActionResult> Favorite(long id) => SetFavorite(id, true);

    [HttpDelete("{id:long}/favorite")]
    public Task<IActionResult> Unfavorite(long id) => SetFavorite(id, false);

    private async Task<IActionResult> SetFavorite(long id, bool favorite)
    {
        var userId = await members.ResolveUserIdAsync(User);
        if (userId is null)
        {
            return Forbid();
        }
        // Unstarring stays open regardless of access, so a star stranded by a visibility
        // change can always be cleared by its owner.
        if (favorite && !await members.CanAccessAsync(id, userId.Value))
        {
            return Forbid();
        }
        await svc.SetFavoriteAsync(id, userId.Value, favorite);
        return NoContent();
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateProjectDto dto, [FromServices] IUserService users)
    {
        var userId = await members.ResolveUserIdAsync(User);

        // Creation is permission-gated: PROJECT_CREATOR for projects, PROGRAM_CREATOR for
        // programs (assigned by system admins on the System page). System admins hold both
        // implicitly.
        if (!Services.SystemAdmin.IsSystemAdmin(User))
        {
            var me = userId is null ? null : await users.GetDtoAsync(userId.Value);
            var wantsProgram = dto.Type == (int)DataAccess.PlannerContext.Entities.Planner.ProjectType.Program;
            var allowed = wantsProgram ? me?.IsProgramCreator == true : me?.IsProjectCreator == true;
            if (!allowed)
            {
                return Forbid();
            }
        }

        var created = await svc.AddAsync(dto, CurrentUser);

        // The creator becomes the project's first admin.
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

    // ---- Plugins ----
    // The system-enabled plugins and whether this project has them on. Project admins use
    // this in settings; saving goes through UpdateProjectDto.DisabledPlugins.
    [HttpGet("{id:long}/plugins")]
    public async Task<IActionResult> GetPlugins(long id, [FromServices] Resources.PluginGate gate)
    {
        if (!await members.IsAdminAsync(id, User))
        {
            return Forbid();
        }
        var result = Resources.PluginCatalog.Plugins
            .Where(p => gate.IsPluginEnabled(p.Name))
            .Select(p => new ProjectPluginDto
            {
                Name = p.Name,
                Enabled = gate.IsPluginEnabledForProject(p.Name, id),
            })
            .ToList();
        return Ok(result);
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

    // The members' handles on external communication services (Mattermost out of the box),
    // fanned out to IMemberContactProvider plugins. Resolved LIVE by email on every call —
    // nothing is persisted, so renames on the service show up on the next fetch.
    [HttpGet("{id:long}/members/contacts")]
    public async Task<IActionResult> GetMemberContacts(
        long id,
        [FromServices] IEnumerable<IMemberContactProvider> contactProviders,
        [FromServices] Resources.PluginGate gate,
        CancellationToken ct)
    {
        if (!await members.CanAccessAsync(id, User))
        {
            return Forbid();
        }

        var emails = (await members.ListAsync(id))
            .Select(m => m.Email)
            .Where(e => !string.IsNullOrWhiteSpace(e))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var result = new List<MemberContactDto>();
        foreach (var provider in contactProviders.Where(p => gate.IsEnabledForProject(p, id)))
        {
            foreach (var contact in await provider.GetContactsAsync(emails, ct))
            {
                result.Add(new MemberContactDto
                {
                    Provider = provider.Key,
                    ProviderName = provider.DisplayName,
                    Email = contact.Email,
                    Handle = contact.Handle,
                    Url = contact.Url,
                });
            }
        }
        return Ok(result);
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
