using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/comments")]
public class CommentsController(
    ICommentService svc,
    ICardService cards,
    IProjectMemberService members) : PlannerControllerBase
{
    private async Task<long?> ProjectIdForCardAsync(long cardId)
        => await cards.GetProjectIdAsync(cardId);

    [HttpGet]
    public async Task<IActionResult> GetByCard([FromQuery] long cardId)
    {
        var projectId = await ProjectIdForCardAsync(cardId);
        if (projectId is null || !await members.CanAccessAsync(projectId.Value, User))
        {
            return Forbid();
        }
        return Ok(await svc.GetByCardAsync(cardId));
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateCommentDto dto)
    {
        var projectId = await ProjectIdForCardAsync(dto.CardId);
        if (projectId is null || !await members.CanEditAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var created = await svc.AddAsync(dto, CurrentUser);
        return Ok(created);
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        var cardId = await svc.GetCardIdAsync(id);
        if (cardId is null)
        {
            return NotFound();
        }
        var projectId = await ProjectIdForCardAsync(cardId.Value);
        if (projectId is null || !await members.CanEditAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var deleted = await svc.DeleteAsync(id);
        return deleted ? NoContent() : NotFound();
    }
}
