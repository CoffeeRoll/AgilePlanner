using AgilePlanner.ApiService.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// A project's dependency graph: the links among a scope's cards, checked against the plan
/// (Specs/DependencyGraph.md). Links themselves are made and changed through cardlinks.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/projects/{projectId:long}/dependencies")]
public class DependenciesController(IDependencyGraphService svc, IProjectMemberService members)
    : PlannerControllerBase
{
    /// <summary>
    /// The graph of a scope: <c>scope=card&amp;id={cardId}&amp;depth={1-3}</c>,
    /// <c>scope=sprint&amp;id={sprintId}</c>, <c>scope=container&amp;id={cardId}</c>,
    /// <c>scope=backlog</c> or <c>scope=all</c> (the backlog and every open sprint).
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Get(long projectId, [FromQuery] string? scope, [FromQuery] long? id, [FromQuery] int? depth)
    {
        if (!await members.CanAccessAsync(projectId, User))
        {
            return Forbid();
        }
        return Ok(await svc.GetAsync(projectId, scope, id, depth, pid => members.CanAccessAsync(pid, User)));
    }

    /// <summary>
    /// Problem counts for each active and planned sprint, for the planning page's sprint headers.
    /// </summary>
    [HttpGet("problems")]
    public async Task<IActionResult> GetProblems(long projectId)
    {
        if (!await members.CanAccessAsync(projectId, User))
        {
            return Forbid();
        }
        return Ok(await svc.GetProblemCountsAsync(projectId, pid => members.CanAccessAsync(pid, User)));
    }
}
