using AgilePlanner.ApiService.Repositories.Search;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AgilePlanner.ApiService.Services.Search;

/// <summary>
/// The operators' names in a filter sent as data (<c>gte</c>), and how the text syntax writes
/// them (<c>&gt;=</c>).
/// </summary>
public static class SearchOperatorNames
{
    private static readonly IReadOnlyDictionary<SearchOperator, string> Names = new Dictionary<SearchOperator, string>
    {
        [SearchOperator.In] = "in",
        [SearchOperator.Contains] = "contains",
        [SearchOperator.GreaterThan] = "gt",
        [SearchOperator.GreaterOrEqual] = "gte",
        [SearchOperator.LessThan] = "lt",
        [SearchOperator.LessOrEqual] = "lte",
        [SearchOperator.Between] = "between",
        [SearchOperator.Has] = "has",
    };

    private static readonly IReadOnlyDictionary<string, SearchOperator> ByName =
        Names.ToDictionary(n => n.Value, n => n.Key, StringComparer.OrdinalIgnoreCase);

    public static string NameOf(SearchOperator op) => Names[op];

    public static SearchOperator? Parse(string? name) =>
        name is not null && ByName.TryGetValue(name, out var op) ? op : null;

    /// <summary>
    /// The comparison prefix the text syntax puts before a value, or null for the operators it
    /// writes some other way.
    /// </summary>
    public static string? Prefix(SearchOperator op) => op switch
    {
        SearchOperator.GreaterThan => ">",
        SearchOperator.GreaterOrEqual => ">=",
        SearchOperator.LessThan => "<",
        SearchOperator.LessOrEqual => "<=",
        _ => null,
    };

    /// <summary>
    /// The operator as a person reads it in an error message.
    /// </summary>
    public static string Display(SearchOperator op) => Prefix(op) ?? op switch
    {
        SearchOperator.Between => "a range",
        SearchOperator.Has => "has:",
        _ => NameOf(op),
    };
}
