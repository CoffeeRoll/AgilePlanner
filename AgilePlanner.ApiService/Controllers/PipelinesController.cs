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
    public async Task<IActionResult> GetByProject([FromQuery] long projectId, CancellationToken ct)
    {
        if (!await members.CanAccessAsync(projectId, User))
        {
            return Forbid();
        }
        return Ok(await svc.GetByProjectAsync(projectId, ct));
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

    /// <summary>Runs the pipeline on its OWN CI job: the runner provisions the pipeline's
    /// dedicated job (creating it if needed), syncs the definition onto it, and triggers it,
    /// so every pipeline keeps an independent run history in the CI service. The job is then
    /// auto-attached as this pipeline's reference and remembered, so its status and "Open in CI"
    /// resolve per-pipeline. 200 with a result payload; 400 when no CI runner is configured.</summary>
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

        // The first CI runner enabled for this project provisions the pipeline's own job. Only
        // Jenkins ships out of the box; matching by a linked job is no longer needed since each
        // pipeline gets its own job derived from its identity.
        var runner = runners.FirstOrDefault(r => gate.IsEnabledForProject(r, pipeline.ProjectId));
        if (runner is null)
        {
            return BadRequest("No CI runner is configured for this project (e.g. enable the Jenkins plugin).");
        }

        // All services share the Keycloak SSO, so the caller's own bearer token rides along:
        // a CI service configured against the same realm records the run as that user. The
        // definition and identity ride along too — the runner ensures the pipeline's job exists,
        // syncs the stages edited here onto it, then triggers it.
        var authorization = Request.Headers.Authorization.ToString();
        var context = new PluginSdk.PipelineRunContext
        {
            UserName = CurrentUser,
            UserAccessToken = authorization.StartsWith("Bearer ", System.StringComparison.OrdinalIgnoreCase)
                ? authorization["Bearer ".Length..]
                : null,
            Definition = pipeline.Definition,
            ProjectId = pipeline.ProjectId,
            PipelineNumber = pipeline.Number,
        };

        var result = await runner.ProvisionAndRunAsync(context, ct);

        // Remember the pipeline's own job and attach it as a reference, so its status and
        // "Open in CI" become per-pipeline. Attaching resolves the job (populating its status);
        // prefer the canonical ref url so browse enrichment matches it exactly.
        if (!string.IsNullOrWhiteSpace(result.Url))
        {
            var link = await resources.AttachToPipelineAsync(
                id, new AttachResourceDto { Input = result.Url }, CurrentUser, ct);
            await svc.SetJobUrlAsync(id, link?.Resource.Url ?? result.Url);
        }

        return Ok(new PipelineRunResultDto { Started = result.Started, Message = result.Message, Url = result.Url });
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
