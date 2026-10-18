using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// Manual test executions: start a run of a test plan (snapshotting its steps), record
/// per-step outcomes as the tester works, and set the overall result when finishing.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/testruns")]
public class TestRunsController(
    ITestRunService svc,
    ITestPlanService plans,
    IProjectMemberService members) : PlannerControllerBase
{
    /// <summary>
    /// Runs of one plan (?testPlanId=) or all of a project's (?projectId=), newest
    /// first, without step details.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] long? testPlanId, [FromQuery] long? projectId)
    {
        if (testPlanId.HasValue)
        {
            var planProjectId = await plans.GetProjectIdAsync(testPlanId.Value);
            if (planProjectId is null || !await members.CanAccessAsync(planProjectId.Value, User))
            {
                return Forbid();
            }
            return Ok(await svc.GetByPlanAsync(testPlanId.Value));
        }
        if (projectId.HasValue)
        {
            if (!await members.CanAccessAsync(projectId.Value, User))
            {
                return Forbid();
            }
            return Ok(await svc.GetByProjectAsync(projectId.Value));
        }
        return Invalid(TestRunErrors.ScopeRequired());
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

    /// <summary>
    /// Starts a run: snapshots the plan's current steps, all "pending".
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Start(CreateTestRunDto dto)
    {
        var projectId = await plans.GetProjectIdAsync(dto.TestPlanId);
        if (projectId is null)
        {
            return NotFound();
        }
        if (!await members.CanEditAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var created = await svc.StartAsync(dto.TestPlanId, CurrentUser);
        return created is null ? NotFound() : CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    /// <summary>
    /// Overall status/notes. Leaving "in-progress" stamps the completion time; a
    /// finished run is locked, and only a project admin can reopen it.
    /// </summary>
    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, UpdateTestRunDto dto)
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
        if (await svc.IsCompletedAsync(id) && !await members.IsAdminAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var updated = await svc.UpdateAsync(id, dto);
        return updated is null ? NotFound() : Ok(updated);
    }

    /// <summary>
    /// One step's outcome, saved as the tester works through the run.
    /// </summary>
    [HttpPut("steps/{stepId:long}")]
    public async Task<IActionResult> UpdateStep(long stepId, UpdateTestRunStepDto dto)
    {
        var projectId = await svc.GetProjectIdForStepAsync(stepId);
        if (projectId is null)
        {
            return NotFound();
        }
        if (!await members.CanEditAsync(projectId.Value, User))
        {
            return Forbid();
        }
        // Step results are part of the finished record - an admin has to reopen the run first.
        if (await svc.IsStepRunCompletedAsync(stepId))
        {
            return Problem(TestRunErrors.Complete(), StatusCodes.Status409Conflict);
        }
        var updated = await svc.UpdateStepAsync(stepId, dto);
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
