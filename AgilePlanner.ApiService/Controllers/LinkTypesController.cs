using AgilePlanner.ApiService.Services;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>Application-level link relations, shared by all projects.</summary>
[ApiController]
[Authorize]
[Route("api/v1/linktypes")]
public class LinkTypesController(LinkTypeService svc) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll() => Ok(await svc.GetAllAsync());

    [HttpPost]
    public async Task<IActionResult> Create(CreateLinkTypeDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.ForwardLabel))
        {
            return BadRequest("A forward label is required.");
        }
        return Ok(await svc.AddAsync(dto));
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        var type = await svc.GetDtoAsync(id);
        if (type is null)
        {
            return NotFound();
        }
        if (type.IsBuiltIn)
        {
            return BadRequest("Built-in link types cannot be deleted.");
        }
        var deleted = await svc.DeleteAsync(id);
        return deleted ? NoContent() : NotFound();
    }
}
