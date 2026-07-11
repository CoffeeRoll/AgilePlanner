using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>Per-project, per-card-type workflow states. Anyone with project access can read
/// the workflow; only project admins can change it.</summary>
[ApiController]
[Authorize]
[Route("api/v1/projects/{projectId:long}/workflow")]
public class WorkflowController(
    IWorkflowService svc,
    IProjectMemberService members) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(long projectId, [FromQuery] int cardType)
    {
        if (!await members.CanAccessAsync(projectId, User))
        {
            return Forbid();
        }
        return Ok(await svc.ListAsync(projectId, (CardType)cardType));
    }

    [HttpPost]
    public async Task<IActionResult> Add(long projectId, CreateWorkflowStateDto dto)
    {
        if (!await members.IsAdminAsync(projectId, User))
        {
            return Forbid();
        }
        try
        {
            return Ok(await svc.AddAsync(projectId, dto));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpDelete("{stateId:long}")]
    public async Task<IActionResult> Delete(long projectId, long stateId)
    {
        if (!await members.IsAdminAsync(projectId, User))
        {
            return Forbid();
        }
        var deleted = await svc.DeleteAsync(projectId, stateId);
        return deleted ? NoContent() : BadRequest("State not found, or it is a built-in state that cannot be deleted.");
    }
}
