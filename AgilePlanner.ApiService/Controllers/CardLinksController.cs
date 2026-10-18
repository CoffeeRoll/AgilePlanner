using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;
using AgilePlanner.ApiService.Services;

namespace AgilePlanner.ApiService.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/cardlinks")]
public class CardLinksController(
    ICardLinkService svc,
    IProjectMemberService members) : PlannerControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetForCard([FromQuery] long cardId)
    {
        var projectId = await svc.GetProjectIdForCardAsync(cardId);
        if (!await members.CanAccessAsync(projectId, User))
        {
            return Forbid();
        }
        return Ok(await svc.GetForCardAsync(cardId, pid => members.CanAccessAsync(pid, User)));
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateCardLinkDto dto)
    {
        // Cross-project links are allowed: the caller must be able to EDIT the source
        // project and at least SEE the target project.
        var projectId = await svc.GetProjectIdForCardAsync(dto.SourceCardId);
        if (!await members.CanEditAsync(projectId, User))
        {
            return Forbid();
        }
        var targetProjectId = await svc.GetProjectIdForCardAsync(dto.TargetCardId);
        if (targetProjectId is null || !await members.CanAccessAsync(targetProjectId.Value, User))
        {
            return Forbid();
        }
        var created = await svc.AddAsync(dto);
        return created is null
            ? Invalid(CardLinkErrors.CannotLink())
            : Ok(created);
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        // Either side's editors may remove a cross-project link.
        var projectIds = await svc.GetProjectIdsForLinkAsync(id);
        if (projectIds.Count == 0)
        {
            return NotFound();
        }
        var canEditAny = false;
        foreach (var projectId in projectIds)
        {
            if (await members.CanEditAsync(projectId, User))
            {
                canEditAny = true;
                break;
            }
        }
        if (!canEditAny)
        {
            return Forbid();
        }
        var deleted = await svc.DeleteAsync(id);
        return deleted ? NoContent() : NotFound();
    }
}
