using System;
using System.Collections.Generic;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Card tag normalization, shared by the create and update paths (and unit
/// tested - keep it pure).
/// </summary>
public static class CardTags
{
    public const int MaxTags = 20;
    public const int MaxLength = 40;

    /// <summary>
    /// Trims, drops empties, truncates over-long tags, dedupes case-insensitively
    /// (the first spelling wins), and caps the count. Never returns null.
    /// </summary>
    public static List<string> Normalize(IEnumerable<string>? tags)
    {
        var result = new List<string>();
        if (tags is null)
        {
            return result;
        }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in tags)
        {
            var tag = (raw ?? string.Empty).Trim();
            if (tag.Length == 0)
            {
                continue;
            }
            if (tag.Length > MaxLength)
            {
                tag = tag[..MaxLength];
            }
            if (seen.Add(tag))
            {
                result.Add(tag);
            }
            if (result.Count >= MaxTags)
            {
                break;
            }
        }
        return result;
    }
}
