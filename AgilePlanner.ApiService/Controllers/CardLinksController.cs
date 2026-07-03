using AgilePlanner.ApiService.Services;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/cardlinks")]
public class CardLinksController(CardLinkService svc, ProjectMemberService members) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetForCard([FromQuery] long cardId)
    {
        var projectId = await svc.GetProjectIdForCardAsync(cardId);
        if (projectId is null || !await members.CanAccessAsync(projectId.Value, User))
        {
            return Forbid();
        }
        return Ok(await svc.GetForCardAsync(cardId));
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateCardLinkDto dto)
    {
        var projectId = await svc.GetProjectIdForCardAsync(dto.SourceCardId);
        if (projectId is null || !await members.CanEditAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var created = await svc.AddAsync(dto);
        return created is null
            ? BadRequest("Cards must exist, be different, live in the same project, and not already be linked.")
            : Ok(created);
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        var projectId = await svc.GetProjectIdForLinkAsync(id);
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
