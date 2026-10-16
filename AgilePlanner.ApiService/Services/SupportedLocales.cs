using System;
using System.Collections.Generic;
using System.Linq;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// The locales this deployment can render, and the one it falls back to.
/// </summary>
/// <remarks>
/// One list, sent to the client with each user's preferences rather than repeated there, so a locale
/// is added in one place.
/// <para>
/// Adding one is more than appending to this list. It needs catalogs for it first
/// (Specs/Internationalization.md 5.2); a locale accepted here before those exist is a choice the
/// interface cannot honor, and a user who picked it would see English and reasonably conclude the
/// setting is broken.
/// </para>
/// </remarks>
public static class SupportedLocales
{
    public const string Default = "en-US";

    public static IReadOnlyList<string> All { get; } = [Default];

    /// <summary>
    /// The supported tag matching <paramref name="tag"/>, in its canonical case, or null.
    /// </summary>
    /// <remarks>
    /// BCP 47 tags compare case-insensitively, so "en-us" is en-US. Stored canonically, so a later
    /// comparison anywhere does not have to remember that.
    /// </remarks>
    public static string? Match(string tag) =>
        All.FirstOrDefault(t => string.Equals(t, tag.Trim(), StringComparison.OrdinalIgnoreCase));
}
