using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.ApiService.Services.Search;
using AgilePlanner.Dtos.Search;
using AgilePlanner.PluginSdk;
using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Controllers;

/// <summary>
/// What a query bar needs besides the search itself: the fields it can offer, and values for them
/// (Specs/AdvancedSearch.md D4). The search runs at POST cards/search.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/search")]
public class SearchController(IProjectMemberService members, IMapper mapper) : PlannerControllerBase
{
    /// <summary>
    /// Every field a search can name, with its operators and keywords: the core fields, and the
    /// plugin fields enabled in a project the caller can read, or in the one project named.
    /// </summary>
    /// <param name="projectId">One project the caller can read, for its plugin fields alone.</param>
    [HttpGet("fields")]
    public async Task<IActionResult> Fields(
        [FromQuery] long? projectId,
        [FromServices] PluginSearchFields pluginFields,
        [FromServices] IPluginGate gate)
    {
        IReadOnlyCollection<long> projectIds;
        if (projectId is long id)
        {
            if (!await members.CanAccessAsync(id, User))
            {
                return Forbid();
            }
            projectIds = [id];
        }
        else
        {
            projectIds = await ReadableAsync();
        }
        return Ok(mapper.Map<List<SearchFieldDto>>(pluginFields.For(projectIds, gate).All));
    }

    /// <summary>
    /// Values a field could take, from the projects the caller can read.
    /// </summary>
    /// <param name="field">The field's key, such as <c>assignee</c>.</param>
    /// <param name="search">What has been typed of the value so far.</param>
    [HttpGet("values")]
    public async Task<IActionResult> Values(
        [FromQuery] string? field,
        [FromQuery] string? search,
        [FromServices] SearchValueSuggester suggester)
    {
        return Ok(await suggester.SuggestAsync(field, search, await ReadableAsync()));
    }

    private async Task<IReadOnlyCollection<long>> ReadableAsync()
    {
        var userId = await members.ResolveUserIdAsync(User);
        return userId is null ? [] : await members.AccessibleProjectIdsAsync(userId.Value);
    }
}
