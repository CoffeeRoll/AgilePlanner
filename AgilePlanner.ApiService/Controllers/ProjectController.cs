using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.LiveNotices;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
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
    IProjectMemberService members,
    LiveNoticeHub liveNotices,
    IMapper mapper) : PlannerControllerBase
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
    // read access, so you can only star what you can actually see - and a project that later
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

    /// <summary>
    /// What key a project would be created with - the collision resolution the create path has
    /// always done silently, answered while the dialog is still open.
    /// </summary>
    /// <remarks>
    /// Gated to the people who can act on the answer: someone who may create a project or program,
    /// or the admin of the project being edited (<paramref name="projectId"/>) - who is not
    /// necessarily a creator, and would otherwise be refused an answer about their own project.
    ///
    /// Keys are globally unique so this necessarily reports on projects the caller cannot see, and
    /// that is not a new disclosure: creating a project already reveals a key was taken by handing
    /// back one that is not what was asked for. The gate keeps even that weak signal away from
    /// everyone with nothing to do with it.
    /// </remarks>
    [HttpGet("key-check")]
    public async Task<IActionResult> CheckKey(
        [FromQuery] string? key,
        [FromQuery] string? name,
        [FromQuery] long? projectId,
        [FromServices] IUserService users)
    {
        if (!Services.SystemAdmin.IsSystemAdmin(User))
        {
            var userId = await members.ResolveUserIdAsync(User);
            var me = userId is null ? null : await users.GetDtoAsync(userId.Value);
            var canCreate = me?.IsProjectCreator == true || me?.IsProgramCreator == true;
            var editsThisProject = projectId is long id && await members.IsAdminAsync(id, User);
            if (!canCreate && !editsThisProject)
            {
                return Forbid();
            }
        }
        return Ok(await svc.CheckKeyAsync(key, name, projectId));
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
        var updated = await svc.UpdateAsync(id, dto);
        return updated is null ? NotFound() : Ok(updated);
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
    public async Task<IActionResult> GetPlugins(
        long id,
        [FromServices] Resources.PluginGate gate,
        [FromServices] Resources.PluginGrantStore grants,
        CancellationToken ct)
    {
        if (!await members.IsAdminAsync(id, User))
        {
            return Forbid();
        }
        var result = new List<ProjectPluginDto>();
        foreach (var p in Resources.PluginCatalog.Plugins.Where(p => gate.IsPluginEnabled(p.Name)))
        {
            result.Add(await DescribePluginAsync(p, id, gate, grants, ct));
        }
        return Ok(result);
    }

    /// <summary>
    /// A project admin narrowing what a plugin may do here, and deciding whether it may act with
    /// NO USER present. The latter is off by default and is this project's call alone - system-level
    /// approval says the plugin may do a thing somewhere, not that it may do it here unattended
    /// (Specs/PluginDataAccess.md D1).
    /// </summary>
    [HttpPut("{id:long}/plugins/{name}")]
    public async Task<IActionResult> SetPluginSettings(
        long id,
        string name,
        SetProjectPluginSettingsDto dto,
        [FromServices] Resources.PluginGate gate,
        [FromServices] Resources.PluginGrantStore grants,
        CancellationToken ct)
    {
        if (!await members.IsAdminAsync(id, User))
        {
            return Forbid();
        }
        var plugin = Resources.PluginCatalog.FindByName(name);
        if (plugin is null || !gate.IsPluginEnabled(plugin.Name))
        {
            return NotFound();
        }

        await grants.SetProjectSettingsAsync(plugin.Name, id,
            new Resources.PluginProjectSettings(dto.WithheldCapabilities, dto.SystemActorAllowed), ct);

        return Ok(await DescribePluginAsync(plugin, id, gate, grants, ct));
    }

    /// <summary>
    /// One plugin as a project sees it: what the plugin declares, from the map, and what this
    /// project allows it.
    /// </summary>
    private async Task<ProjectPluginDto> DescribePluginAsync(
        Resources.LoadedPlugin plugin,
        long projectId,
        Resources.PluginGate gate,
        Resources.PluginGrantStore grants,
        CancellationToken ct)
    {
        var settings = await grants.GetProjectSettingsAsync(plugin.Name, projectId, ct);
        var dto = mapper.Map<ProjectPluginDto>(plugin);
        dto.Enabled = gate.IsPluginEnabledForProject(plugin.Name, projectId);
        dto.EffectiveCapabilities = [.. await grants.EffectiveCapabilitiesAsync(plugin.Name, projectId, ct)];
        dto.WithheldCapabilities = [.. settings.Withheld];
        dto.SystemActorAllowed = settings.SystemActorAllowed;
        return dto;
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

    // NOTE: the Team page's contact chips (member handles on external communication services)
    // are served by the owning feature plugin's own controller, not core.

    [HttpPost("{id:long}/members")]
    public async Task<IActionResult> AddMember(long id, AddProjectMemberDto dto)
    {
        if (!await members.IsAdminAsync(id, User))
        {
            return Forbid();
        }
        var added = await members.AddAsync(id, dto);
        return added is null ? Problem(ProjectErrors.UserNotFound(), StatusCodes.Status404NotFound) : Ok(added);
    }

    [HttpPut("{id:long}/members/{userId:guid}")]
    public async Task<IActionResult> UpdateMemberRole(long id, Guid userId, UpdateMemberRoleDto dto)
    {
        if (!await members.IsAdminAsync(id, User))
        {
            return Forbid();
        }
        var ok = await members.UpdateRoleAsync(id, userId, dto.Role);
        return ok ? NoContent() : Invalid(ProjectErrors.CannotChangeRole());
    }

    [HttpDelete("{id:long}/members/{userId:guid}")]
    public async Task<IActionResult> RemoveMember(long id, Guid userId)
    {
        if (!await members.IsAdminAsync(id, User))
        {
            return Forbid();
        }
        var ok = await members.RemoveAsync(id, userId);
        if (!ok)
        {
            return Invalid(ProjectErrors.CannotRemoveMember());
        }

        // Their open streams end, on every project: each reconnects and has its access checked
        // again, which also covers the projects this membership reached through a program.
        liveNotices.CloseUser(userId);
        return NoContent();
    }
}
