using AgilePlanner.ApiService.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// The levels of the card hierarchy, lowest first. Application-wide and not secret, so anyone
/// signed in can read them: a page needs them to lay out containers by level. See
/// Specs/CardHierarchy.md, "Levels".
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/card-levels")]
public class HierarchyLevelsController(ICardTypeCatalog catalog) : PlannerControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get() => Ok(await catalog.GetLevelsAsync());
}
