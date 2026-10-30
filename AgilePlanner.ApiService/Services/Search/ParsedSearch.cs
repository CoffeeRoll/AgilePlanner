using AgilePlanner.Dtos.Search;
using System.Collections.Generic;

namespace AgilePlanner.ApiService.Services.Search;

/// <summary>
/// Search text, read into a filter, with where each clause was written.
/// </summary>
/// <remarks>
/// The spans exist for errors found after parsing, such as a user name that matches nobody: the
/// error can still point at the words that caused it. A filter sent as data has no spans, and its
/// errors say so with a position of -1.
/// </remarks>
public sealed class ParsedSearch
{
    public required SearchFilterDto Filter { get; init; }

    /// <summary>
    /// Each clause's position in the text, keyed by the node itself.
    /// </summary>
    public required IReadOnlyDictionary<SearchNodeDto, TextSpan> Spans { get; init; }
}
