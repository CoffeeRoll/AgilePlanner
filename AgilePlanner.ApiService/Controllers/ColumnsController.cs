using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/columns")]
public class ColumnsController(
    IColumnService svc,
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

    // Changing board structure (columns) is restricted to project admins.
    [HttpPost]
    public async Task<IActionResult> Create(CreateBoardColumnDto dto)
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
    public async Task<IActionResult> Update(long id, UpdateBoardColumnDto dto)
    {
        if (!await IsColumnAdminAsync(id))
        {
            return Forbid();
        }
        var updated = await svc.UpdateAsync(id, dto);
        return updated is null ? NotFound() : Ok(updated);
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        if (!await IsColumnAdminAsync(id))
        {
            return Forbid();
        }
        try
        {
            var deleted = await svc.DeleteAsync(id);
            return deleted ? NoContent() : NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message); // board minimums
        }
    }

    private async Task<bool> IsColumnAdminAsync(long columnId)
    {
        var column = await svc.GetDtoAsync(columnId);
        if (column is null)
        {
            return false;
        }
        var projectId = await ProjectIdForBoardAsync(column.BoardId);
        return projectId is not null && await members.IsAdminAsync(projectId.Value, User);
    }
}
