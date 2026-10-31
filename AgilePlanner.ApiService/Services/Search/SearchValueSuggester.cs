using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Services.Interfaces;
using AgilePlanner.Dtos.Search;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Search;

/// <summary>
/// Values a field could take, from the data the caller can read: what a query bar offers after
/// <c>assignee:</c> or <c>sprint:</c> (Specs/AdvancedSearch.md D4).
/// </summary>
/// <remarks>
/// Each suggestion is written the way a search names it, so picking one always produces a value
/// the search accepts. Everything but people comes from the readable projects only, as a search's
/// own lookups do. People come from the same directory the member pickers search.
/// </remarks>
public sealed class SearchValueSuggester(
    IProjectRepository _projects,
    IUserRepository _users,
    ISprintRepository _sprints,
    ICardTypeCatalog _cardTypes,
    ICardRepository _cards)
{
    /// <summary>
    /// The most suggestions one request returns.
    /// </summary>
    public const int Limit = 20;

    /// <param name="field">The field's key. One the search does not know has nothing to suggest:
    /// a query bar asks while the key is still being typed, and the search itself says what is wrong
    /// with it when it runs.</param>
    /// <param name="search">What has been typed of the value so far. Matched anywhere in the value
    /// or what it names, ignoring case. Empty suggests the first few.</param>
    /// <param name="projectIds">The readable scope, checked by the caller.</param>
    public async Task<IReadOnlyList<SearchValueDto>> SuggestAsync(
        string? field, string? search, IReadOnlyCollection<long> projectIds)
    {
        var definition = string.IsNullOrWhiteSpace(field) ? null : SearchFields.Find(field);
        var term = (search ?? string.Empty).Trim();
        if (definition is null || term.Length > SearchQueryParser.MaxValueLength)
        {
            return [];
        }

        if (definition.Kind == SearchFieldKind.User)
        {
            // Already matched by the directory, which also matches emails a suggestion never shows.
            return [.. await PeopleAsync(term)];
        }

        IEnumerable<SearchValueDto> suggestions = definition.Kind switch
        {
            SearchFieldKind.Project => await ProjectsAsync(projectIds),
            SearchFieldKind.CardType => await TypesAsync(projectIds),
            SearchFieldKind.State => Named(await _cards.GetStatesAsync(projectIds)),
            SearchFieldKind.Tag => Named(await _cards.GetTagsAsync(projectIds)),
            SearchFieldKind.Sprint => await SprintsAsync(projectIds),
            SearchFieldKind.CardRef => await CardsAsync(term, projectIds),
            _ => [],
        };
        return [.. suggestions
            .Where(s => Matches(s, term))
            .OrderBy(s => StartsWith(s, term) ? 0 : 1)
            .Take(Limit)];
    }

    private async Task<IEnumerable<SearchValueDto>> ProjectsAsync(IReadOnlyCollection<long> projectIds) =>
        (await _projects.GetByIdsAsync(projectIds))
            .OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
            .Select(p => new SearchValueDto { Value = p.Key, Detail = p.Name });

    /// <summary>
    /// The built-in types and every custom one the readable projects inherit, each name once.
    /// </summary>
    private async Task<IEnumerable<SearchValueDto>> TypesAsync(IReadOnlyCollection<long> projectIds)
    {
        var names = new List<string>();
        foreach (var projectId in projectIds)
        {
            names.AddRange((await _cardTypes.GetForProjectAsync(projectId)).Select(t => t.Name));
        }
        return Named(names);
    }

    /// <summary>
    /// Sprint names, the active ones first. One name can be a sprint in several projects, which a
    /// search matches together, so it is suggested once with the projects it is in.
    /// </summary>
    private async Task<IEnumerable<SearchValueDto>> SprintsAsync(IReadOnlyCollection<long> projectIds)
    {
        var keys = (await _projects.GetByIdsAsync(projectIds)).ToDictionary(p => p.Id, p => p.Key);
        return (await _sprints.GetByProjectIdsAsync(projectIds))
            .GroupBy(s => s.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Any(s => s.IsActive))
            .ThenByDescending(g => g.Max(s => s.StartDate ?? DateTime.MinValue))
            .Select(g => new SearchValueDto
            {
                Value = g.Key,
                Detail = string.Join(", ", g.Select(s => keys.GetValueOrDefault(s.ProjectId)).OfType<string>().Distinct().Order()),
            });
    }

    private async Task<IEnumerable<SearchValueDto>> PeopleAsync(string term) =>
        (await _users.SearchAsync(term, Limit)).Select(u => new SearchValueDto
        {
            Value = u.Username,
            Detail = string.Join(" ", new[] { u.FirstName, u.LastName }.Where(n => !string.IsNullOrWhiteSpace(n))) is { Length: > 0 } name
                ? name
                : null,
        });

    /// <summary>
    /// Cards by title or ref, as the link pickers find them. Nothing until something is typed: a
    /// first page of arbitrary cards is no help in choosing one.
    /// </summary>
    private async Task<IEnumerable<SearchValueDto>> CardsAsync(string term, IReadOnlyCollection<long> projectIds)
    {
        if (term.Length == 0)
        {
            return [];
        }
        var keys = (await _projects.GetByIdsAsync(projectIds)).ToDictionary(p => p.Id, p => p.Key);
        return (await _cards.SearchAcrossAsync(projectIds, term, typeId: null, Limit))
            .Where(c => keys.ContainsKey(c.ProjectId))
            .Select(c => new SearchValueDto { Value = $"{keys[c.ProjectId]}-{c.Number}", Detail = c.Title });
    }

    /// <summary>
    /// Names as stored, each once ignoring case, in alphabetical order.
    /// </summary>
    private static IEnumerable<SearchValueDto> Named(IEnumerable<string> names) => names
        .Select(n => n.Trim())
        .Where(n => n.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Order(StringComparer.OrdinalIgnoreCase)
        .Select(n => new SearchValueDto { Value = n });

    private static bool Matches(SearchValueDto suggestion, string term) =>
        term.Length == 0
        || suggestion.Value.Contains(term, StringComparison.OrdinalIgnoreCase)
        || (suggestion.Detail?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false);

    private static bool StartsWith(SearchValueDto suggestion, string term) =>
        suggestion.Value.StartsWith(term, StringComparison.OrdinalIgnoreCase);
}
