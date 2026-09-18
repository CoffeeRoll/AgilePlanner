using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/testplans")]
public class TestPlansController(
    ITestPlanService svc,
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

    [HttpPost]
    public async Task<IActionResult> Create(CreateTestPlanDto dto)
    {
        if (!await members.CanEditAsync(dto.ProjectId, User))
        {
            return Forbid();
        }
        var created = await svc.AddAsync(dto, CurrentUser);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, UpdateTestPlanDto dto)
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

    /// <summary>
    /// Replaces the plan's ordered step list - the editor always saves it whole
    /// (existing ids updated, missing removed, new added).
    /// </summary>
    [HttpPut("{id:long}/steps")]
    public async Task<IActionResult> SaveSteps(long id, SaveTestPlanStepsDto dto)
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
        return Ok(await svc.SaveStepsAsync(id, dto));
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
