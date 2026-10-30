using AgilePlanner.ApiService.Repositories.Search;
using AgilePlanner.Dtos.Search;
using System.Collections.Generic;

namespace AgilePlanner.ApiService.Services.Search;

/// <summary>
/// A search ready to run, and the filter it came from with its keys and operators made canonical.
/// </summary>
/// <param name="Where">What every result must pass, every value resolved. Null matches everything.</param>
/// <param name="Sort">The sort keys, first to last.</param>
/// <param name="Filter">The filter as checked, which the response returns so a builder shows what
/// the server understood.</param>
public sealed record ResolvedSearch(CardCondition? Where, IReadOnlyList<CardSortKey> Sort, SearchFilterDto Filter);
