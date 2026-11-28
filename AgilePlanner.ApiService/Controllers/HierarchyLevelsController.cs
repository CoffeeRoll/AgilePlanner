using AgilePlanner.ApiService.Services;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// The levels of the card hierarchy, lowest first. Application-wide and not secret, so anyone
/// signed in can read them: a page needs them to lay out containers by level. Only system admins
/// change them. See Specs/CardHierarchy.md, "Levels".
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/card-levels")]
public class HierarchyLevelsController(ICardTypeCatalog catalog, HierarchyLevelService levels) : PlannerControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get() => Ok(await catalog.GetLevelsAsync());

    [HttpPost]
    public async Task<IActionResult> Add(UpsertHierarchyLevelDto dto)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        return Ok(await levels.AddAsync(dto));
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Rename(long id, UpsertHierarchyLevelDto dto)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        var renamed = await levels.RenameAsync(id, dto);
        return renamed is null ? NotFound() : Ok(renamed);
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        return await levels.DeleteAsync(id) ? NoContent() : NotFound();
    }
}
