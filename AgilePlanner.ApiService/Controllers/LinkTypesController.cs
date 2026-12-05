using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// Application-level link relations - one shared pool for every project. Reading is
/// open to all users (editors need the labels); managing the pool is a system-admin concern
/// (the System settings page).
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/linktypes")]
public class LinkTypesController(ILinkTypeService svc) : PlannerControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll() => Ok(await svc.GetAllAsync());

    [HttpPost]
    public async Task<IActionResult> Create(CreateLinkTypeDto dto)
    {
        if (!Services.SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        if (string.IsNullOrWhiteSpace(dto.ForwardLabel))
        {
            return Invalid(LinkTypeErrors.ForwardLabelRequired());
        }
        if (dto.SetsOrder && Services.LinkTypeService.IsSymmetric(dto.ForwardLabel, dto.ReverseLabel))
        {
            return Invalid(LinkTypeErrors.SymmetricCannotOrder());
        }
        return Ok(await svc.AddAsync(dto));
    }

    /// <summary>
    /// Turns "Sets an order" on or off. Labels are fixed once a type exists.
    /// </summary>
    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, UpdateLinkTypeDto dto)
    {
        if (!Services.SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        var type = await svc.GetDtoAsync(id);
        if (type is null)
        {
            return NotFound();
        }
        if (dto.SetsOrder && Services.LinkTypeService.IsSymmetric(type.ForwardLabel, type.ReverseLabel))
        {
            return Invalid(LinkTypeErrors.SymmetricCannotOrder());
        }
        return Ok(await svc.UpdateAsync(id, dto));
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id)
    {
        if (!Services.SystemAdmin.IsSystemAdmin(User))
        {
            return Forbid();
        }
        var type = await svc.GetDtoAsync(id);
        if (type is null)
        {
            return NotFound();
        }
        if (type.IsBuiltIn)
        {
            return Invalid(LinkTypeErrors.BuiltIn());
        }
        var deleted = await svc.DeleteAsync(id);
        return deleted ? NoContent() : NotFound();
    }
}
