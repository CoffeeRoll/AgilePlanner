using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>The project's stage library: reusable pipeline stages.</summary>
[ApiController]
[Authorize]
[Route("api/v1/stagetemplates")]
public class StageTemplatesController(
    IStageTemplateService svc,
    IProjectMemberService members) : PlannerControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetByProject([FromQuery] long projectId)
    {
        if (!await members.CanAccessAsync(projectId, User))
        {
            return Forbid();
        }
        return Ok(await svc.GetByProjectAsync(projectId));
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateStageTemplateDto dto)
    {
        if (!await members.CanEditAsync(dto.ProjectId, User))
        {
            return Forbid();
        }
        return Ok(await svc.AddAsync(dto, CurrentUser));
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, UpdateStageTemplateDto dto)
    {
        var projectId = await svc.GetProjectIdAsync(id);
        if (projectId is null)
        {
            return NotFound();
        }
        if (!await members.CanEditAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var updated = await svc.UpdateAsync(id, dto);
        return updated is null ? NotFound() : Ok(updated);
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        var projectId = await svc.GetProjectIdAsync(id);
        if (projectId is null)
        {
            return NotFound();
        }
        if (!await members.CanEditAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var deleted = await svc.DeleteAsync(id);
        return deleted ? NoContent() : NotFound();
    }
}
