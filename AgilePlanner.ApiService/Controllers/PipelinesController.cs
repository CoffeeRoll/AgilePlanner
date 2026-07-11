using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/pipelines")]
public class PipelinesController(
    IPipelineService svc,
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
    public async Task<IActionResult> Create(CreatePipelineDto dto)
    {
        if (!await members.CanEditAsync(dto.ProjectId, User))
        {
            return Forbid();
        }
        var created = await svc.AddAsync(dto, CurrentUser);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, UpdatePipelineDto dto)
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

    /// <summary>Triggers the pipeline's linked CI job (its first "job"-kind reference whose
    /// provider plugin registered an <see cref="PluginSdk.IPipelineRunner"/> — Jenkins out of
    /// the box). Always 200 with a result payload once a runnable job is found; 400 when the
    /// pipeline has no runnable job reference.</summary>
    [HttpPost("{id:long}/run")]
    public async Task<IActionResult> Run(
        long id,
        [FromServices] IResourceService resources,
        [FromServices] IEnumerable<PluginSdk.IPipelineRunner> runners,
        [FromServices] Resources.PluginGate gate,
        CancellationToken ct)
    {
        var pipeline = await svc.GetDtoAsync(id);
        if (pipeline is null)
        {
            return NotFound();
        }
        if (!await members.CanEditAsync(pipeline.ProjectId, User))
        {
            return Forbid();
        }

        // All services share the Keycloak SSO, so the caller's own bearer token rides along:
        // a CI service configured against the same realm records the run as that user. The
        // definition rides along too — the runner syncs it onto the CI job before triggering,
        // so the stages edited here are what actually executes.
        var authorization = Request.Headers.Authorization.ToString();
        var context = new PluginSdk.PipelineRunContext
        {
            UserName = CurrentUser,
            UserAccessToken = authorization.StartsWith("Bearer ", System.StringComparison.OrdinalIgnoreCase)
                ? authorization["Bearer ".Length..]
                : null,
            Definition = pipeline.Definition,
        };

        var enabled = runners.Where(r => gate.IsEnabledForProject(r, pipeline.ProjectId)).ToList();
        foreach (var link in await resources.GetForPipelineAsync(id, ct))
        {
            var url = link.Resource.Url;
            if (link.Resource.Kind != "job" || url is null)
            {
                continue;
            }
            var runner = enabled.FirstOrDefault(r => r.Key == link.Resource.Provider && r.CanRun(url));
            if (runner is null)
            {
                continue;
            }
            var result = await runner.TriggerAsync(url, context, ct);
            return Ok(new PipelineRunResultDto { Started = result.Started, Message = result.Message, Url = result.Url });
        }
        return BadRequest("Link a CI job (e.g. a Jenkins job) in this pipeline's references first.");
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
