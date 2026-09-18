using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/swimlanes")]
public class SwimlanesController(
    ISwimlaneService svc,
    IBoardService boards,
    IProjectMemberService members) : ControllerBase
{
    private async Task<long?> ProjectIdForBoardAsync(long boardId)
        => (await boards.GetDtoAsync(boardId))?.ProjectId;

    [HttpGet]
    public async Task<IActionResult> GetByBoard([FromQuery] long boardId)
    {
        var projectId = await ProjectIdForBoardAsync(boardId);
        if (projectId is null || !await members.CanAccessAsync(projectId.Value, User))
        {
            return Forbid();
        }
        return Ok(await svc.GetByBoardAsync(boardId));
    }

    [HttpGet("{id:long}")]
    public async Task<IActionResult> Get(long id)
    {
        var dto = await svc.GetDtoAsync(id);
        if (dto is null)
        {
            return NotFound();
        }
        var projectId = await ProjectIdForBoardAsync(dto.BoardId);
        if (projectId is null || !await members.CanAccessAsync(projectId.Value, User))
        {
            return Forbid();
        }
        return Ok(dto);
    }

    // Changing board structure (swimlanes) is restricted to project admins.
    [HttpPost]
    public async Task<IActionResult> Create(CreateSwimlaneDto dto)
    {
        var projectId = await ProjectIdForBoardAsync(dto.BoardId);
        if (projectId is null || !await members.IsAdminAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var created = await svc.AddAsync(dto);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, UpdateSwimlaneDto dto)
    {
        if (!await IsSwimlaneAdminAsync(id))
        {
            return Forbid();
        }
        var updated = await svc.UpdateAsync(id, dto);
        return updated is null ? NotFound() : Ok(updated);
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        if (!await IsSwimlaneAdminAsync(id))
        {
            return Forbid();
        }
        var deleted = await svc.DeleteAsync(id);
        return deleted ? NoContent() : NotFound();
    }

    private async Task<bool> IsSwimlaneAdminAsync(long swimlaneId)
    {
        var swimlane = await svc.GetDtoAsync(swimlaneId);
        if (swimlane is null)
        {
            return false;
        }
        var projectId = await ProjectIdForBoardAsync(swimlane.BoardId);
        return projectId is not null && await members.IsAdminAsync(projectId.Value, User);
    }
}
