using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// A card's checklist. Reading it needs access to the card's project, changing it needs edit
/// rights there, as for the card itself.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/cards/{cardId:long}/checklist")]
public class ChecklistController(
    IChecklistService svc,
    ICardService cards,
    IProjectMemberService members) : PlannerControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(long cardId)
    {
        var projectId = await cards.GetProjectIdAsync(cardId);
        if (projectId is null)
        {
            return NotFound();
        }
        if (!await members.CanAccessAsync(projectId.Value, User))
        {
            return Forbid();
        }
        return Ok(await svc.GetAsync(cardId));
    }

    [HttpPost]
    public async Task<IActionResult> Add(long cardId, CreateChecklistItemDto dto)
    {
        if (await RefusedEditAsync(cardId) is { } refused)
        {
            return refused;
        }
        return Ok(await svc.AddAsync(cardId, dto));
    }

    [HttpPatch("{itemId:long}")]
    public async Task<IActionResult> Update(long cardId, long itemId, UpdateChecklistItemDto dto)
    {
        if (await RefusedEditAsync(cardId) is { } refused)
        {
            return refused;
        }
        var updated = await svc.UpdateAsync(cardId, itemId, dto);
        return updated is null ? NotFound() : Ok(updated);
    }

    [HttpDelete("{itemId:long}")]
    public async Task<IActionResult> Delete(long cardId, long itemId)
    {
        if (await RefusedEditAsync(cardId) is { } refused)
        {
            return refused;
        }
        return await svc.DeleteAsync(cardId, itemId) ? NoContent() : NotFound();
    }

    [HttpPut("order")]
    public async Task<IActionResult> Reorder(long cardId, ReorderChecklistDto dto)
    {
        if (await RefusedEditAsync(cardId) is { } refused)
        {
            return refused;
        }
        return Ok(await svc.ReorderAsync(cardId, dto.ItemIds));
    }

    /// <summary>
    /// Why the caller may not change this card's checklist, or null when they may.
    /// </summary>
    private async Task<IActionResult?> RefusedEditAsync(long cardId)
    {
        var projectId = await cards.GetProjectIdAsync(cardId);
        if (projectId is null)
        {
            return NotFound();
        }
        return await members.CanEditAsync(projectId.Value, User) ? null : Forbid();
    }
}
