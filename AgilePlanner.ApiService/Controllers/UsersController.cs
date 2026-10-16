using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Account;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/users")]
public class UsersController(
    IUserService svc,
    IProjectMemberService members,
    IUserPreferencesService preferences) : PlannerControllerBase
{
    // With search/limit this is a capped typeahead query; without them it returns everything
    // (kept for legacy callers - the SPA always passes a limit).
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? search, [FromQuery] int? limit)
    {
        if (search is not null || limit is not null)
        {
            return Ok(await svc.SearchAsync(search ?? "", limit ?? 20));
        }
        return Ok(await svc.GetAllAsync());
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id)
    {
        var dto = await svc.GetDtoAsync(id);
        return dto is null ? NotFound() : Ok(dto);
    }

    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        // Resolve robustly (the JWT 'sub' may be remapped to NameIdentifier). Return NotFound -
        // not 401 - when the token is valid but no app user matches, so callers don't treat a
        // missing profile row as "signed out".
        var userId = await members.ResolveUserIdAsync(User);
        if (userId is null)
        {
            return NotFound();
        }

        var dto = await svc.GetDtoAsync(userId.Value);
        if (dto is null)
        {
            return NotFound();
        }
        // Describes the requesting principal: gates the System settings page.
        dto.IsSystemAdmin = Services.SystemAdmin.IsSystemAdmin(User);
        return Ok(dto);
    }

    [HttpPut("me")]
    public async Task<IActionResult> UpdateMe(UpdateProfileDto dto)
    {
        var userId = await members.ResolveUserIdAsync(User);
        if (userId is null)
        {
            return NotFound();
        }

        var updated = await svc.UpdateProfileAsync(userId.Value, dto);
        return updated is null ? NotFound() : Ok(updated);
    }

    /// <summary>
    /// The requesting user's preferences.
    /// </summary>
    /// <remarks>
    /// Only ever "me". There is deliberately no route taking a user id: nobody, administrators
    /// included, has a reason to read or set another person's language, and an endpoint that could
    /// would need an authorization rule this one does not.
    /// </remarks>
    [HttpGet("me/preferences")]
    public async Task<IActionResult> GetMyPreferences()
    {
        var userId = await members.ResolveUserIdAsync(User);
        return userId is null ? NotFound() : Ok(await preferences.GetAsync(userId.Value));
    }

    /// <summary>
    /// Replaces the requesting user's preferences.
    /// </summary>
    [HttpPut("me/preferences")]
    public async Task<IActionResult> UpdateMyPreferences(UpdateUserPreferencesDto dto)
    {
        var userId = await members.ResolveUserIdAsync(User);
        if (userId is null)
        {
            return NotFound();
        }

        var (updated, error) = await preferences.UpdateAsync(userId.Value, dto);
        return error is null ? Ok(updated) : Invalid(error);
    }

    // The three writes below administer OTHER people's accounts, so they are system-admin only.
    // Reads and the search typeahead stay open to any signed-in user: assignee and mention
    // pickers need them, and they expose no more than the directory everyone already shares.
    // Editing your OWN profile is "me" above, which needs no special role.

    [HttpPost]
    public async Task<IActionResult> Create(CreateUserDto dto)
    {
        if (!Services.SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        var created = await svc.AddAsync(dto);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, UpdateUserDto dto)
    {
        if (!Services.SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        var updated = await svc.UpdateAsync(id, dto);
        return updated is null ? NotFound() : Ok(updated);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        if (!Services.SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        var deleted = await svc.DeleteAsync(id);
        return deleted ? NoContent() : NotFound();
    }
}
