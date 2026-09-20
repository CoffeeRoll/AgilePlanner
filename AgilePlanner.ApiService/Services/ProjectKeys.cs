using System;
using System.Collections.Generic;
using System.Linq;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// How a project key is derived from what the user typed, and how a collision is resolved.
/// </summary>
/// <remarks>
/// Pure, and separated from <see cref="ProjectService"/>, because these rules are now answered in
/// two places: when a project is created, and while the create dialog is still open and asking
/// "what key will I actually get?". Two implementations of this would drift, and the way they would
/// drift is the worst kind - the dialog would promise a key the server then quietly changed, which
/// is the behaviour this exists to stop.
/// </remarks>
public static class ProjectKeys
{
    /// <summary>
    /// Keys are short because they prefix every card ref ("AGP-42").
    /// </summary>
    public const int MaxLength = 6;

    /// <summary>
    /// The fallback when a name yields no usable letters at all.
    /// </summary>
    public const string Fallback = "PRJ";

    /// <summary>
    /// The key a name or a requested key becomes, BEFORE any collision is resolved: a requested key
    /// sanitized, or initials taken from the name.
    /// </summary>
    public static string Derive(string? requested, string? name)
    {
        var key = new string((requested ?? "").Where(char.IsLetterOrDigit).Take(MaxLength).ToArray())
            .ToUpperInvariant();
        if (key.Length > 0)
        {
            return key;
        }

        // Two or more words read as initials ("Agile Planner" -> AP); one word keeps its opening
        // letters ("Checkout" -> CHE), which is what a person would have abbreviated it to.
        var words = (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => char.IsLetterOrDigit(w[0]))
            .ToList();
        key = words.Count >= 2
            ? string.Concat(words.Take(4).Select(w => char.ToUpperInvariant(w[0])))
            : new string((name ?? "").Where(char.IsLetter).Take(3).ToArray()).ToUpperInvariant();

        return key.Length == 0 ? Fallback : key;
    }

    /// <summary>
    /// The first key not already in use: the base, or the base with a number appended.
    /// </summary>
    /// <remarks>
    /// Compared case-insensitively because keys are displayed uppercase and matched that way
    /// everywhere else - "agp" and "AGP" would be the same key to every human who read them.
    /// </remarks>
    public static string NextAvailable(string baseKey, IReadOnlyCollection<string> existingKeys)
    {
        var existing = existingKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!existing.Contains(baseKey))
        {
            return baseKey;
        }
        for (var i = 2; ; i++)
        {
            var candidate = baseKey + i;
            if (!existing.Contains(candidate))
            {
                return candidate;
            }
        }
    }
}
