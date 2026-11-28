using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// The card types available in a project: the built-ins plus any custom types the project (or an
/// ancestor program) defines. Anyone with project access can read them; only project admins
/// create, edit or delete custom types. Built-ins are read-only.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/projects/{projectId:long}/card-types")]
public class CardTypesController(
    ICardTypeCatalog catalog,
    IProjectMemberService members) : PlannerControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(long projectId)
    {
        // Same read gate as the rest of a project's data.
        if (!await members.CanAccessAsync(projectId, User))
        {
            return Forbid();
        }
        return Ok(await catalog.GetForProjectAsync(projectId));
    }

    [HttpPost]
    public async Task<IActionResult> Create(long projectId, UpsertCardTypeDto dto)
    {
        if (!await members.IsAdminAsync(projectId, User))
        {
            return Forbid();
        }
        return Ok(await catalog.CreateAsync(projectId, dto));
    }

    [HttpPut("{typeId:long}")]
    public async Task<IActionResult> Update(long projectId, long typeId, UpsertCardTypeDto dto)
    {
        if (!await members.IsAdminAsync(projectId, User))
        {
            return Forbid();
        }
        var updated = await catalog.UpdateAsync(projectId, typeId, dto);
        return updated is null
            ? Problem(CardTypeErrors.NotCustom(), StatusCodes.Status404NotFound)
            : Ok(updated);
    }

    /// <summary>
    /// Hides a type this project can see from its pickers, and those of the projects under it, or
    /// shows it again. Cards that have the type keep it.
    /// </summary>
    [HttpPut("{typeId:long}/hidden")]
    public async Task<IActionResult> SetHidden(long projectId, long typeId, SetCardTypeHiddenDto dto)
    {
        if (!await members.IsAdminAsync(projectId, User))
        {
            return Forbid();
        }
        return await catalog.SetHiddenAsync(projectId, typeId, dto.Hidden) ? NoContent() : NotFound();
    }

    [HttpDelete("{typeId:long}")]
    public async Task<IActionResult> Delete(long projectId, long typeId)
    {
        if (!await members.IsAdminAsync(projectId, User))
        {
            return Forbid();
        }
        return await catalog.DeleteAsync(projectId, typeId) switch
        {
            CardTypeDeleteResult.Deleted => NoContent(),
            CardTypeDeleteResult.NotFound => NotFound(),
            CardTypeDeleteResult.BuiltIn => Invalid(CardTypeErrors.BuiltIn()),
            CardTypeDeleteResult.InUse => Invalid(CardTypeErrors.InUse()),
            _ => Invalid(CardTypeErrors.NotDeleted()),
        };
    }
}
