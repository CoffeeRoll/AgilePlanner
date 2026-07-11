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
    IProjectMemberService members) : ControllerBase
{
    // With search/limit this is a capped typeahead query; without them it returns everything
    // (kept for legacy callers — the SPA always passes a limit).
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
        // Resolve robustly (the JWT 'sub' may be remapped to NameIdentifier). Return NotFound —
        // not 401 — when the token is valid but no app user matches, so callers don't treat a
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

    [HttpPost]
    public async Task<IActionResult> Create(CreateUserDto dto)
    {
        var created = await svc.AddAsync(dto);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, UpdateUserDto dto)
    {
        var updated = await svc.UpdateAsync(id, dto);
        return updated is null ? NotFound() : Ok(updated);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var deleted = await svc.DeleteAsync(id);
        return deleted ? NoContent() : NotFound();
    }
}
