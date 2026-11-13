using AgilePlanner.ApiService.Repositories.Search;
using AgilePlanner.Dtos.Search;
using System.Collections.Generic;
using System.Linq;

namespace AgilePlanner.ApiService.Services.Search;

/// <summary>
/// Writes a filter as search text: the canonical form, which <see cref="SearchQueryParser"/> reads
/// back into the same filter.
/// </summary>
/// <remarks>
/// That round trip is the promise the builder rests on (Specs/AdvancedSearch.md D3): a search built
/// from chips can always be shown as text, and text can always be shown as chips, with nothing lost
/// either way. A filter whose only node is a group is written as a top-level OR, without
/// parentheses, since that is how it would have been typed.
/// </remarks>
public static class SearchQueryFormatter
{
    /// <param name="filter">A filter whose keys and operators are already canonical, as the
    /// resolver returns them.</param>
    public static string Format(SearchFilterDto filter)
    {
        var parts = new List<string>();
        if (filter.All is [{ Any: { } only }])
        {
            parts.Add(Alternatives(only));
        }
        else
        {
            parts.AddRange(filter.All.Select(Node));
        }
        if (filter.Sort.Count > 0)
        {
            parts.Add("sort:" + string.Join(",", filter.Sort.Select(s => (s.Desc ? "-" : "") + s.Field)));
        }
        return string.Join(" ", parts);
    }

    private static string Alternatives(IEnumerable<SearchAlternativeDto> alternatives) =>
        string.Join(" OR ", alternatives.Select(a => string.Join(" ", a.All.Select(Node))));

    private static string Node(SearchNodeDto node)
    {
        if (node.Any is { } any)
        {
            return "(" + Alternatives(any) + ")";
        }

        var negate = node.Negate ? "-" : "";
        var op = SearchOperatorNames.Parse(node.Op);
        if (op == SearchOperator.Has)
        {
            return $"{negate}has:{node.Field}";
        }
        if (node.Field == SearchFields.TextKey && node.Values.Count == 1)
        {
            return negate + Value(node.Values[0], freeText: true);
        }
        if (op is { } comparison && SearchOperatorNames.Prefix(comparison) is { } prefix)
        {
            return $"{negate}{node.Field}:{prefix}{Value(node.Values[0])}";
        }
        if (op == SearchOperator.Between)
        {
            return $"{negate}{node.Field}:{Value(node.Values[0])}..{Value(node.Values[1])}";
        }
        return $"{negate}{node.Field}:{string.Join(",", node.Values.Select(v => Value(v)))}";
    }

    /// <summary>
    /// A value, quoted only when the parser would otherwise read it as something else.
    /// </summary>
    /// <param name="freeText">A bare word, where a leading "-" would negate it, a ":" would make it a
    /// qualifier, and "OR" would be the operator.</param>
    private static string Value(string value, bool freeText = false)
    {
        var quote = value.Length == 0
            || value.Any(c => char.IsWhiteSpace(c) || c is '"' or '(' or ')' or ',' or '\\')
            || value.Contains("..")
            || value.StartsWith('>')
            || value.StartsWith('<')
            || (freeText && (value.StartsWith('-') || value.Contains(':') || value == "OR"));
        return quote
            ? "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""
            : value;
    }
}
