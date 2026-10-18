using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/boards")]
public class BoardsController(
    IBoardService svc,
    ISprintService sprints,
    IProjectMemberService members) : PlannerControllerBase
{

    // A sprint's own board (its own columns), auto-provisioned on first view.
    [HttpGet("for-sprint/{sprintId:long}")]
    public async Task<IActionResult> ForSprint(long sprintId)
    {
        var sprint = await sprints.GetDtoAsync(sprintId);
        if (sprint is null)
        {
            return NotFound();
        }
        if (!await members.CanAccessAsync(sprint.ProjectId, User))
        {
            return Forbid();
        }
        var board = await svc.GetOrCreateForSprintAsync(sprintId, CurrentUser);
        return board is null ? NotFound() : Ok(board);
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] long? projectId)
    {
        if (projectId.HasValue)
        {
            if (!await members.CanAccessAsync(projectId.Value, User))
            {
                return Forbid();
            }
            return Ok(await svc.GetByProjectAsync(projectId.Value));
        }
        // Never the whole table: an unscoped listing would expose members-only projects'
        // boards to any signed-in user.
        return Invalid(BoardErrors.ProjectIdRequired());
    }

    [HttpGet("{id:long}")]
    public async Task<IActionResult> Get(long id)
    {
        var dto = await svc.GetDtoAsync(id);
        if (dto is null)
        {
            return NotFound();
        }
        if (!await members.CanAccessAsync(dto.ProjectId, User))
        {
            return Forbid();
        }
        return Ok(dto);
    }

    // Board configuration is restricted to project admins.
    [HttpPost]
    public async Task<IActionResult> Create(CreateBoardDto dto)
    {
        if (!await members.IsAdminAsync(dto.ProjectId, User))
        {
            return Forbid();
        }
        var created = await svc.AddAsync(dto, CurrentUser);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, UpdateBoardDto dto)
    {
        var board = await svc.GetDtoAsync(id);
        if (board is null)
        {
            return NotFound();
        }
        if (!await members.IsAdminAsync(board.ProjectId, User))
        {
            return Forbid();
        }
        var updated = await svc.UpdateAsync(id, dto);
        return updated is null ? NotFound() : Ok(updated);
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        var board = await svc.GetDtoAsync(id);
        if (board is null)
        {
            return NotFound();
        }
        if (!await members.IsAdminAsync(board.ProjectId, User))
        {
            return Forbid();
        }
        var deleted = await svc.DeleteAsync(id);
        return deleted ? NoContent() : NotFound();
    }
}
