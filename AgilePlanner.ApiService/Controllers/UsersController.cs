using AgilePlanner.ApiService.Services;
using AgilePlanner.Dtos.Account;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/users")]
public class UsersController(UserService svc, ProjectMemberService members) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll() => Ok(await svc.GetAllAsync());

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
        return dto is null ? NotFound() : Ok(dto);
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
