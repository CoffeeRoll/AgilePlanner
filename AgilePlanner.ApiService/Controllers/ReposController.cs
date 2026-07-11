using AgilePlanner.ApiService.Resources;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.PluginSdk;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// Source-control operations fanned out to <see cref="IRepositoryProvider"/> plugins (Gitea
/// out of the box): list repositories/branches and create a branch for a task — the Jira-style
/// "create branch" flow. Providers from plugins disabled system-wide or for the project are
/// filtered out, and repository visibility is that of each plugin's configured credentials.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/repos")]
public class ReposController(
    IEnumerable<IRepositoryProvider> providers,
    PluginGate gate,
    IProjectMemberService members,
    IResourceService resources) : PlannerControllerBase
{
    private IEnumerable<IRepositoryProvider> ForProject(long projectId) =>
        providers.Where(p => gate.IsEnabledForProject(p, projectId));

    [HttpGet]
    public async Task<IActionResult> GetRepositories([FromQuery] long projectId, CancellationToken ct)
    {
        if (!await members.CanAccessAsync(projectId, User))
        {
            return Forbid();
        }
        var result = new List<RepositoryDto>();
        foreach (var provider in ForProject(projectId))
        {
            foreach (var repo in await provider.ListRepositoriesAsync(ct))
            {
                result.Add(new RepositoryDto
                {
                    Provider = provider.Key,
                    FullName = repo.FullName,
                    DefaultBranch = repo.DefaultBranch,
                    HtmlUrl = repo.HtmlUrl,
                    CloneUrl = repo.CloneUrl,
                });
            }
        }
        return Ok(result);
    }

    [HttpGet("branches")]
    public async Task<IActionResult> GetBranches(
        [FromQuery] long projectId, [FromQuery] string provider, [FromQuery] string repo, CancellationToken ct)
    {
        if (!await members.CanAccessAsync(projectId, User))
        {
            return Forbid();
        }
        var match = ForProject(projectId).FirstOrDefault(p => p.Key == provider);
        return match is null
            ? NotFound("No such repository provider is enabled for this project.")
            : Ok(await match.ListBranchesAsync(repo, ct));
    }

    [HttpPost("branches")]
    public async Task<IActionResult> CreateBranch(CreateBranchDto dto, CancellationToken ct)
    {
        if (!await members.CanEditAsync(dto.ProjectId, User))
        {
            return Forbid();
        }
        if (string.IsNullOrWhiteSpace(dto.Name) || string.IsNullOrWhiteSpace(dto.FromBranch))
        {
            return BadRequest("A branch name and a source branch are required.");
        }
        var match = ForProject(dto.ProjectId).FirstOrDefault(p => p.Key == dto.Provider);
        if (match is null)
        {
            return NotFound("No such repository provider is enabled for this project.");
        }

        var created = await match.CreateBranchAsync(dto.Repository, dto.Name.Trim(), dto.FromBranch, ct);
        if (created is null)
        {
            return BadRequest("The branch couldn't be created — it may already exist, or the service is unreachable.");
        }

        // Link the branch to the task so it shows up in the card's references.
        if (dto.CardId is long cardId && created.Url is not null)
        {
            await resources.AttachToCardAsync(cardId,
                new AttachResourceDto { Input = created.Url, Relation = "has branch" }, CurrentUser, ct);
        }

        return Ok(new CreatedBranchDto { Name = created.Name, Url = created.Url });
    }
}
