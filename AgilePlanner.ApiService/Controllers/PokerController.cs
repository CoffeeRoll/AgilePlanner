using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/cards/{cardId:long}/votes")]
public class PokerController(
    IPokerService svc,
    ICardService cards,
    IProjectMemberService members) : ControllerBase
{
    private async Task<long?> ProjectIdAsync(long cardId)
        => await cards.GetProjectIdAsync(cardId);

    [HttpGet]
    public async Task<IActionResult> Get(long cardId)
    {
        var projectId = await ProjectIdAsync(cardId);
        if (projectId is null || !await members.CanAccessAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var viewerId = await members.ResolveUserIdAsync(User);
        var state = await svc.GetStateAsync(cardId, viewerId);
        return state is null ? NotFound() : Ok(state);
    }

    [HttpPut]
    public async Task<IActionResult> Cast(long cardId, CastPokerVoteDto dto)
    {
        var projectId = await ProjectIdAsync(cardId);
        if (projectId is null || !await members.CanEditAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var userId = await members.ResolveUserIdAsync(User);
        if (userId is null)
        {
            return NotFound();
        }
        var ok = await svc.CastAsync(cardId, userId.Value, dto.Points);
        return ok ? NoContent() : NotFound();
    }

    [HttpPost("reveal")]
    public async Task<IActionResult> Reveal(long cardId)
    {
        var projectId = await ProjectIdAsync(cardId);
        if (projectId is null || !await members.CanEditAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var ok = await svc.RevealAsync(cardId);
        return ok ? NoContent() : NotFound();
    }

    [HttpDelete]
    public async Task<IActionResult> Clear(long cardId)
    {
        var projectId = await ProjectIdAsync(cardId);
        if (projectId is null || !await members.CanEditAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var ok = await svc.ClearAsync(cardId);
        return ok ? NoContent() : NotFound();
    }
}
