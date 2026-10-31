using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.ApiService.Services.Search;
using AgilePlanner.Dtos.Search;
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
    /// Every field a search can name, with its operators and keywords.
    /// </summary>
    [HttpGet("fields")]
    public IActionResult Fields() => Ok(mapper.Map<List<SearchFieldDto>>(SearchFields.All));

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
        var userId = await members.ResolveUserIdAsync(User);
        IReadOnlyCollection<long> projectIds = userId is null ? [] : await members.AccessibleProjectIdsAsync(userId.Value);
        return Ok(await suggester.SuggestAsync(field, search, projectIds));
    }
}
