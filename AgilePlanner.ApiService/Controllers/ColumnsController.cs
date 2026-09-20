using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Threading.Tasks;
using AgilePlanner.ApiService.Services;

namespace AgilePlanner.ApiService.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/columns")]
public class ColumnsController(
    IColumnService svc,
    IBoardService boards,
    IProjectMemberService members) : PlannerControllerBase
{


    [HttpGet]
    public async Task<IActionResult> GetByBoard([FromQuery] long boardId)
    {
        var projectId = await boards.ProjectIdForBoardAsync(boardId);
        if (!await members.CanAccessAsync(projectId, User))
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
        var projectId = await boards.ProjectIdForBoardAsync(dto.BoardId);
        if (!await members.CanAccessAsync(projectId, User))
        {
            return Forbid();
        }
        return Ok(dto);
    }

    // Changing board structure (columns) is restricted to project admins.
    [HttpPost]
    public async Task<IActionResult> Create(CreateBoardColumnDto dto)
    {
        var projectId = await boards.ProjectIdForBoardAsync(dto.BoardId);
        if (!await members.IsAdminAsync(projectId, User))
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
            return Invalid(ex.Message); // board minimums
        }
    }

    private async Task<bool> IsColumnAdminAsync(long columnId)
    {
        var column = await svc.GetDtoAsync(columnId);
        if (column is null)
        {
            return false;
        }
        var projectId = await boards.ProjectIdForBoardAsync(column.BoardId);
        return projectId is not null && await members.IsAdminAsync(projectId.Value, User);
    }
}
