using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// Program hierarchy and the program master timeline. Attaching/detaching a child requires
/// being an ADMIN OF BOTH the program and the child project - a program admin can't annex
/// projects they don't administer, and a project can't choose its own parent.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/programs")]
public class ProgramsController(
    IProgramService programs,
    IProjectMemberService members) : PlannerControllerBase
{
    [HttpGet("{id:long}/children")]
    public async Task<IActionResult> GetChildren(long id)
    {
        if (!await members.CanAccessAsync(id, User))
        {
            return Forbid();
        }
        return Ok(await programs.GetChildrenAsync(id));
    }

    [HttpPost("{id:long}/children")]
    public async Task<IActionResult> AttachChild(long id, AttachProgramChildDto dto)
    {
        if (!await members.IsAdminAsync(id, User) || !await members.IsAdminAsync(dto.ChildProjectId, User))
        {
            return Forbid();
        }
        try
        {
            await programs.AttachChildAsync(id, dto.ChildProjectId);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpDelete("{id:long}/children/{childId:long}")]
    public async Task<IActionResult> DetachChild(long id, long childId)
    {
        if (!await members.IsAdminAsync(id, User) || !await members.IsAdminAsync(childId, User))
        {
            return Forbid();
        }
        var removed = await programs.DetachChildAsync(id, childId);
        return removed ? NoContent() : NotFound();
    }

    [HttpGet("{id:long}/timeline")]
    public async Task<IActionResult> GetTimeline(long id)
    {
        if (!await members.CanAccessAsync(id, User))
        {
            return Forbid();
        }
        var timeline = await programs.GetTimelineAsync(id);
        return timeline is null ? NotFound() : Ok(timeline);
    }

    [HttpGet("{id:long}/report")]
    public async Task<IActionResult> GetReport(long id)
    {
        if (!await members.CanAccessAsync(id, User))
        {
            return Forbid();
        }
        var report = await programs.GetReportAsync(id);
        return report is null ? NotFound() : Ok(report);
    }
}
