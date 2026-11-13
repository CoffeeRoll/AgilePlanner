using System;
using System.Collections.Generic;
using System.Linq;

namespace AgilePlanner.ApiService.Services.Search;

/// <summary>
/// The fields one search can name: the core fields, plus the plugin fields enabled in the
/// projects it reads (<see cref="PluginSearchFields.For"/>).
/// </summary>
public sealed class SearchFieldSet
{
    /// <summary>
    /// The core fields alone, for a search where no plugin field applies.
    /// </summary>
    public static SearchFieldSet Core { get; } = new(SearchFields.All);

    private readonly Dictionary<string, SearchFieldDefinition> _byKey;

    public SearchFieldSet(IEnumerable<SearchFieldDefinition> fields)
    {
        All = [.. fields];
        _byKey = All.ToDictionary(f => f.Key, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<SearchFieldDefinition> All { get; }

    /// <summary>
    /// The field a key names, ignoring case, or null.
    /// </summary>
    public SearchFieldDefinition? Find(string key) => _byKey.GetValueOrDefault(key);

    /// <summary>
    /// The closest key to a misspelt one, for "did you mean". Null when nothing is close: two
    /// edits at most, so a guess is never stranger than the mistake.
    /// </summary>
    public string? Suggest(string key)
    {
        var lowered = key.ToLowerInvariant();
        return All
            .Select(f => (f.Key, Distance: EditDistance(lowered, f.Key.ToLowerInvariant())))
            .Where(c => c.Distance <= 2 && c.Distance < lowered.Length)
            .OrderBy(c => c.Distance)
            .Select(c => c.Key)
            .FirstOrDefault();
    }

    private static int EditDistance(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }
        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }
            (previous, current) = (current, previous);
        }
        return previous[b.Length];
    }
}
