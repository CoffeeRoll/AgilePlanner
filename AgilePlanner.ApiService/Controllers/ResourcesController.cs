using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// The reference graph API: attach any resolvable resource (work items, Gitea PRs/issues,
/// Wiki.js pages, URLs — extensible via provider plugins) to a card, list a card's
/// references, and refresh cached external metadata.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/resources")]
public class ResourcesController(
    IResourceService svc,
    IProjectMemberService members) : PlannerControllerBase
{
    /// <summary>Registered provider plugins, so UIs can stay provider-agnostic. With a
    /// projectId the list excludes plugins that project turned off, so plugin UI hides
    /// per project.</summary>
    [HttpGet("providers")]
    public async Task<IActionResult> GetProviders([FromQuery] long? projectId)
    {
        if (projectId is long pid && !await members.CanAccessAsync(pid, User))
        {
            return Forbid();
        }
        return Ok(svc.GetProviders(projectId));
    }

    /// <summary>Typeahead search across provider plugins so users can confirm a reference is
    /// real before attaching. Hits carry the exact input string to attach.</summary>
    [HttpGet("search")]
    public async Task<IActionResult> Search([FromQuery] long projectId, [FromQuery] string q, CancellationToken ct)
    {
        if (!await members.CanAccessAsync(projectId, User))
        {
            return Forbid();
        }
        if (string.IsNullOrWhiteSpace(q) || q.Trim().Length < 2)
        {
            return Ok(System.Array.Empty<ResourceSearchResultDto>());
        }
        return Ok(await svc.SearchAsync(projectId, q, ct));
    }

    /// <summary>Resolves raw input to a preview without persisting anything.</summary>
    [HttpPost("resolve")]
    public async Task<IActionResult> Resolve(ResolveResourceRequestDto dto, CancellationToken ct)
    {
        if (!await members.CanAccessAsync(dto.ProjectId, User))
        {
            return Forbid();
        }
        var preview = await svc.ResolveAsync(dto.ProjectId, dto.Input, ct);
        return preview is null ? BadRequest("No provider could resolve that input.") : Ok(preview);
    }

    [HttpGet("cards/{cardId:long}")]
    public async Task<IActionResult> GetForCard(long cardId, CancellationToken ct)
    {
        var projectId = await svc.GetProjectIdForCardAsync(cardId);
        if (projectId is null || !await members.CanAccessAsync(projectId.Value, User))
        {
            return Forbid();
        }
        return Ok(await svc.GetForCardAsync(cardId, ct));
    }

    [HttpPost("cards/{cardId:long}")]
    public async Task<IActionResult> Attach(long cardId, AttachResourceDto dto, CancellationToken ct)
    {
        var projectId = await svc.GetProjectIdForCardAsync(cardId);
        if (projectId is null || !await members.CanEditAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var created = await svc.AttachToCardAsync(cardId, dto, CurrentUser, ct);
        return created is null
            ? BadRequest("Nothing could resolve that input. Try a Gitea/Wiki.js URL, a work item ref like AGP-42, or any http(s) link.")
            : Ok(created);
    }

    [HttpGet("requirements/{requirementId:long}")]
    public async Task<IActionResult> GetForRequirement(long requirementId, CancellationToken ct)
    {
        var projectId = await svc.GetProjectIdForRequirementAsync(requirementId);
        if (projectId is null || !await members.CanAccessAsync(projectId.Value, User))
        {
            return Forbid();
        }
        return Ok(await svc.GetForRequirementAsync(requirementId, ct));
    }

    [HttpPost("requirements/{requirementId:long}")]
    public async Task<IActionResult> AttachToRequirement(long requirementId, AttachResourceDto dto, CancellationToken ct)
    {
        var projectId = await svc.GetProjectIdForRequirementAsync(requirementId);
        if (projectId is null || !await members.CanEditAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var created = await svc.AttachToRequirementAsync(requirementId, dto, CurrentUser, ct);
        return created is null
            ? BadRequest("Nothing could resolve that input. Try a Gitea/Wiki.js URL, a work item ref like AGP-42, or any http(s) link.")
            : Ok(created);
    }

    [HttpGet("testplans/{testPlanId:long}")]
    public async Task<IActionResult> GetForTestPlan(long testPlanId, CancellationToken ct)
    {
        var projectId = await svc.GetProjectIdForTestPlanAsync(testPlanId);
        if (projectId is null || !await members.CanAccessAsync(projectId.Value, User))
        {
            return Forbid();
        }
        return Ok(await svc.GetForTestPlanAsync(testPlanId, ct));
    }

    [HttpPost("testplans/{testPlanId:long}")]
    public async Task<IActionResult> AttachToTestPlan(long testPlanId, AttachResourceDto dto, CancellationToken ct)
    {
        var projectId = await svc.GetProjectIdForTestPlanAsync(testPlanId);
        if (projectId is null || !await members.CanEditAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var created = await svc.AttachToTestPlanAsync(testPlanId, dto, CurrentUser, ct);
        return created is null
            ? BadRequest("Nothing could resolve that input. Try a Gitea/Wiki.js URL, a ref like AGP-42 / REQ-7 / TST-3, or any http(s) link.")
            : Ok(created);
    }

    [HttpGet("pipelines/{pipelineId:long}")]
    public async Task<IActionResult> GetForPipeline(long pipelineId, CancellationToken ct)
    {
        var projectId = await svc.GetProjectIdForPipelineAsync(pipelineId);
        if (projectId is null || !await members.CanAccessAsync(projectId.Value, User))
        {
            return Forbid();
        }
        return Ok(await svc.GetForPipelineAsync(pipelineId, ct));
    }

    [HttpPost("pipelines/{pipelineId:long}")]
    public async Task<IActionResult> AttachToPipeline(long pipelineId, AttachResourceDto dto, CancellationToken ct)
    {
        var projectId = await svc.GetProjectIdForPipelineAsync(pipelineId);
        if (projectId is null || !await members.CanEditAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var created = await svc.AttachToPipelineAsync(pipelineId, dto, CurrentUser, ct);
        return created is null
            ? BadRequest("Nothing could resolve that input. Try a Jenkins/Gitea/Wiki.js URL, a ref like AGP-42 / REQ-7 / PL-3, or any http(s) link.")
            : Ok(created);
    }

    [HttpDelete("links/{linkId:long}")]
    public async Task<IActionResult> Detach(long linkId)
    {
        var projectId = await svc.GetProjectIdForLinkAsync(linkId);
        if (projectId is null)
        {
            return NotFound();
        }
        if (!await members.CanEditAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var deleted = await svc.DetachAsync(linkId);
        return deleted ? NoContent() : NotFound();
    }

    /// <summary>The ref's live body via its provider plugin (e.g. a wiki page's markdown).</summary>
    [HttpGet("{refId:long}/content")]
    public async Task<IActionResult> GetContent(long refId, CancellationToken ct)
    {
        var projectId = await svc.GetProjectIdForRefAsync(refId);
        if (projectId is null)
        {
            return NotFound();
        }
        if (!await members.CanAccessAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var content = await svc.GetContentAsync(refId, ct);
        return content is null ? NotFound() : Ok(content);
    }

    /// <summary>Ensures the requirement's wiki page exists (seeded with its markdown, under
    /// the project's root node), links it, and returns the page's view/edit URLs.</summary>
    [HttpPost("requirements/{requirementId:long}/wiki-page")]
    public async Task<IActionResult> PublishRequirementWiki(long requirementId, CancellationToken ct)
    {
        var projectId = await svc.GetProjectIdForRequirementAsync(requirementId);
        if (projectId is null || !await members.CanEditAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var page = await svc.PublishRequirementToWikiAsync(requirementId, CurrentUser, ct);
        return page is null
            ? BadRequest("The Wiki.js integration is not configured or the wiki is unreachable.")
            : Ok(page);
    }

    /// <summary>Re-reads live metadata (title/status) for a ref through its provider.</summary>
    [HttpPost("{refId:long}/refresh")]
    public async Task<IActionResult> Refresh(long refId, CancellationToken ct)
    {
        var projectId = await svc.GetProjectIdForRefAsync(refId);
        if (projectId is null)
        {
            return NotFound();
        }
        if (!await members.CanAccessAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var refreshed = await svc.RefreshAsync(refId, ct);
        return refreshed is null ? NotFound() : Ok(refreshed);
    }
}
