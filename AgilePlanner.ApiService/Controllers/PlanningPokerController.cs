using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// Planning-poker rooms. Any project editor can start a session or vote in one; only the
/// session's FACILITATOR (the initiator) can select the task, reveal votes, apply points,
/// and end the session. Reading a room needs project access only.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/poker/sessions")]
public class PlanningPokerController(
    IPlanningPokerService svc,
    IProjectMemberService members) : PlannerControllerBase
{
    /// <summary>Whether the caller initiated the session (steering rights).</summary>
    private async Task<bool> IsFacilitator(long sessionId)
    {
        var facilitator = await svc.GetFacilitatorAsync(sessionId);
        var userId = await members.ResolveUserIdAsync(User);
        return facilitator is not null && userId is not null && facilitator == userId;
    }

    [HttpGet]
    public async Task<IActionResult> GetOpen([FromQuery] long projectId)
    {
        if (!await members.CanAccessAsync(projectId, User))
        {
            return Forbid();
        }
        return Ok(await svc.GetOpenSessionsAsync(projectId));
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreatePokerSessionDto dto)
    {
        if (!await members.CanEditAsync(dto.ProjectId, User))
        {
            return Forbid();
        }
        var userId = await members.ResolveUserIdAsync(User);
        if (userId is null)
        {
            return Forbid();
        }
        var created = await svc.CreateAsync(dto.ProjectId, userId.Value, CurrentUser);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpGet("{id:long}")]
    public async Task<IActionResult> Get(long id)
    {
        var projectId = await svc.GetProjectIdAsync(id);
        if (projectId is null)
        {
            return NotFound();
        }
        if (!await members.CanAccessAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var viewerId = await members.ResolveUserIdAsync(User);
        var session = await svc.GetSessionAsync(id, viewerId);
        return session is null ? NotFound() : Ok(session);
    }

    /// <summary>Facilitator-only: pick the task to point (resets the round).</summary>
    [HttpPut("{id:long}/card")]
    public async Task<IActionResult> SelectCard(long id, SelectPokerCardDto dto)
    {
        if (!await IsFacilitator(id))
        {
            return Forbid();
        }
        var ok = await svc.SelectCardAsync(id, dto.CardId);
        return ok ? NoContent() : BadRequest("The task must exist in this project and the session must be open.");
    }

    /// <summary>Any project editor in the room casts (or changes) their vote.</summary>
    [HttpPut("{id:long}/vote")]
    public async Task<IActionResult> Cast(long id, CastPokerVoteDto dto)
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
        var userId = await members.ResolveUserIdAsync(User);
        if (userId is null)
        {
            return Forbid();
        }
        var ok = await svc.CastAsync(id, userId.Value, dto.Value);
        return ok ? NoContent() : BadRequest("Voting needs an open session with a selected task and a value from the deck.");
    }

    /// <summary>Facilitator-only: turn the votes face-up.</summary>
    [HttpPost("{id:long}/reveal")]
    public async Task<IActionResult> Reveal(long id)
    {
        if (!await IsFacilitator(id))
        {
            return Forbid();
        }
        var ok = await svc.RevealAsync(id);
        return ok ? NoContent() : NotFound();
    }

    /// <summary>Facilitator-only: clear the round for a re-vote on the same task.</summary>
    [HttpPost("{id:long}/clear")]
    public async Task<IActionResult> Clear(long id)
    {
        if (!await IsFacilitator(id))
        {
            return Forbid();
        }
        var ok = await svc.ClearAsync(id);
        return ok ? NoContent() : NotFound();
    }

    /// <summary>Facilitator-only: write the agreed points to the current task.</summary>
    [HttpPost("{id:long}/apply")]
    public async Task<IActionResult> Apply(long id, ApplyPokerPointsDto dto)
    {
        if (!await IsFacilitator(id))
        {
            return Forbid();
        }
        var ok = await svc.ApplyPointsAsync(id, dto.Points);
        return ok ? NoContent() : BadRequest("The session must be open with a task selected.");
    }

    /// <summary>Ends the session. The facilitator may always end it; project admins may too
    /// (cleanup of rooms whose facilitator left).</summary>
    [HttpDelete("{id:long}")]
    public async Task<IActionResult> End(long id)
    {
        var projectId = await svc.GetProjectIdAsync(id);
        if (projectId is null)
        {
            return NotFound();
        }
        if (!await IsFacilitator(id) && !await members.IsAdminAsync(projectId.Value, User))
        {
            return Forbid();
        }
        var ok = await svc.EndAsync(id);
        return ok ? NoContent() : NotFound();
    }
}
