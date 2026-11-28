using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Services;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// The built-in card types, every project's. They are seeded rows like any other type, and a system
/// admin may change what each does: its level, scope, rules and name (Specs/CardHierarchy.md).
/// Anyone signed in may read them; a project's own list is under projects/{id}/card-types.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/card-types")]
public class BuiltInCardTypesController(ICardTypeCatalog catalog) : PlannerControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get() => Ok(await catalog.GetBuiltInsAsync());

    [HttpPut("{typeId:long}")]
    public async Task<IActionResult> Update(long typeId, UpsertCardTypeDto dto)
    {
        if (!SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        var updated = await catalog.UpdateBuiltInAsync(typeId, dto);
        return updated is null
            ? Problem(CardTypeErrors.NotBuiltIn(), StatusCodes.Status404NotFound)
            : Ok(updated);
    }
}
