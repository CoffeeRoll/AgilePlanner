using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/sprints")]
public class SprintsController(
    ISprintService svc,
    IProjectService projects,
    IProjectMemberService members) : PlannerControllerBase
{

    private async Task<bool> CanAccessSprint(long sprintId)
    {
        var sprint = await svc.GetDtoAsync(sprintId);
        return sprint is not null && await members.CanAccessAsync(sprint.ProjectId, User);
    }

    private async Task<bool> IsSprintAdmin(long sprintId)
    {
        var sprint = await svc.GetDtoAsync(sprintId);
        return sprint is not null && await members.IsAdminAsync(sprint.ProjectId, User);
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] long projectId, [FromQuery] bool activeOnly = false)
    {
        if (!await members.CanAccessAsync(projectId, User))
        {
            return Forbid();
        }
        if (activeOnly)
        {
            var active = await svc.GetActiveAsync(projectId);
            return Ok(active);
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
        // Checked against the dto already in hand rather than through CanAccessSprint, which
        // would fetch the same sprint a second time.
        if (!await members.CanAccessAsync(dto.ProjectId, User))
        {
            return Forbid();
        }
        return Ok(dto);
    }

    // Scope changes recorded while the sprint was active (cards added/removed mid-flight),
    // for the sprint report's scope-change tracking.
    [HttpGet("{id:long}/scope-events")]
    public async Task<IActionResult> GetScopeEvents(long id)
    {
        if (!await CanAccessSprint(id))
        {
            return Forbid();
        }
        return Ok(await svc.GetScopeEventsAsync(id));
    }

    // Creating (and reshaping/deleting) sprints is restricted to project admins; members
    // still plan into them and can activate/complete.
    [HttpPost]
    public async Task<IActionResult> Create(CreateSprintDto dto)
    {
        if (!await members.IsAdminAsync(dto.ProjectId, User))
        {
            return Forbid();
        }

        var created = await svc.AddAsync(dto, CurrentUser);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    /// <summary>
    /// The most sprints one request creates: a quarter of weekly sprints. The Sprints page offers
    /// the same number.
    /// </summary>
    public const int MaxBatch = 12;

    /// <summary>
    /// Several sprints in one project, all created or none, for the Sprints page's "Plan
    /// several...". The same rule as one sprint: a project admin's.
    /// </summary>
    [HttpPost("batch")]
    public async Task<IActionResult> CreateMany(List<CreateSprintDto> dtos)
    {
        if (dtos.Count is 0 or > MaxBatch)
        {
            return Invalid(SprintErrors.BatchSize(MaxBatch));
        }
        var projectId = dtos[0].ProjectId;
        if (dtos.Any(d => d.ProjectId != projectId))
        {
            return Invalid(SprintErrors.BatchProjects());
        }
        if (!await members.IsAdminAsync(projectId, User))
        {
            return Forbid();
        }

        return Ok(await svc.AddManyAsync(dtos, CurrentUser));
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, UpdateSprintDto dto)
    {
        if (!await IsSprintAdmin(id))
        {
            return Forbid();
        }

        var updated = await svc.UpdateAsync(id, dto);
        return updated is null ? NotFound() : Ok(updated);
    }

    [HttpPost("{id:long}/activate")]
    public async Task<IActionResult> Activate(long id)
    {
        var sprint = await svc.GetDtoAsync(id);
        if (sprint is null)
        {
            return NotFound();
        }

        if (!await members.CanEditAsync(sprint.ProjectId, User))
        {
            return Forbid();
        }
        // Dates gate activation only for true sprints; "boards" (sprints disabled) are dateless.
        var project = await projects.GetDtoAsync(sprint.ProjectId);
        if (project?.EnableSprints == true && (sprint.StartDate is null || sprint.EndDate is null))
        {
            return Invalid(SprintErrors.DatesRequiredToActivate());
        }
        var activated = await svc.ActivateAsync(id);
        return activated is null ? NotFound() : Ok(activated);
    }

    [HttpPost("{id:long}/complete")]
    public async Task<IActionResult> Complete(long id)
    {
        var sprint = await svc.GetDtoAsync(id);
        if (sprint is null)
        {
            return NotFound();
        }

        if (!await members.CanEditAsync(sprint.ProjectId, User))
        {
            return Forbid();
        }

        var completed = await svc.CompleteAsync(id);
        return completed is null ? NotFound() : Ok(completed);
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        if (!await IsSprintAdmin(id))
        {
            return Forbid();
        }

        var deleted = await svc.DeleteAsync(id);
        return deleted ? NoContent() : NotFound();
    }
}
