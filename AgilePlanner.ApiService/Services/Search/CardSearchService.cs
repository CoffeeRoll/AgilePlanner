using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories.Search;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Search;
using AgilePlanner.PluginSdk;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Search;

/// <summary>
/// A search from request to results: read the text or take the filter, resolve it within the
/// caller's scope, run it, and say back what was understood (Specs/AdvancedSearch.md D5).
/// </summary>
/// <remarks>
/// The response carries the search twice more, as canonical text and as a filter. A query bar
/// shows the first and a builder the second, and both show what the server understood rather than
/// what was sent, so a search that reads differently from how it was meant is visible at once.
/// </remarks>
public sealed class CardSearchService(
    SearchFilterResolver _resolver,
    ICardService _cards,
    PluginSearchFields _pluginFields,
    IPluginGate _gate) : ICardSearchService
{
    /// <summary>
    /// The largest page a search returns.
    /// </summary>
    public const int MaxLimit = 100;

    public async Task<CardSearchResultDto> SearchAsync(
        CardSearchRequestDto request, Guid? userId, IReadOnlyCollection<long> projectIds)
    {
        if (!string.IsNullOrWhiteSpace(request.Query) && request.Filter is not null)
        {
            throw new ApiErrorException(SearchErrors.QueryAndFilter());
        }

        var resolved = await ResolveAsync(request.Query, request.Filter, request.TimeZone, userId, projectIds);
        var page = await _cards.QueryAsync(new CardSearch
        {
            ProjectIds = projectIds,
            Where = resolved.Where,
            Sort = resolved.Sort,
            Offset = Math.Max(0, request.Offset),
            Limit = Math.Clamp(request.Limit, 1, MaxLimit),
        });
        return new CardSearchResultDto
        {
            Total = page.Total,
            Items = page.Items,
            Query = SearchQueryFormatter.Format(resolved.Filter),
            Filter = resolved.Filter,
        };
    }

    public async Task<CardSearch> PrepareAsync(
        string? query, string? timeZone, Guid? userId, IReadOnlyCollection<long> projectIds)
    {
        var resolved = await ResolveAsync(query, filter: null, timeZone, userId, projectIds);
        return new CardSearch { ProjectIds = projectIds, Where = resolved.Where, Sort = resolved.Sort };
    }

    private Task<ResolvedSearch> ResolveAsync(
        string? query, SearchFilterDto? filter, string? timeZone, Guid? userId, IReadOnlyCollection<long> projectIds)
    {
        var scope = new SearchScope(userId, projectIds, TimeZoneFor(timeZone), DateTime.UtcNow)
        {
            Fields = _pluginFields.For(projectIds, _gate),
        };
        var parsed = filter is null ? SearchQueryParser.Parse(query, scope.Fields) : null;
        return _resolver.ResolveAsync(parsed?.Filter ?? filter!, parsed?.Spans, scope);
    }

    private static TimeZoneInfo TimeZoneFor(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return TimeZoneInfo.Utc;
        }
        return TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone)
            ? zone
            : throw new ApiErrorException(SearchErrors.UnknownTimeZone(id));
    }
}
