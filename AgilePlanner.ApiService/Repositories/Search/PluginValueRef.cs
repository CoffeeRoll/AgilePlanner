using System;
using System.Collections.Generic;

namespace AgilePlanner.ApiService.Repositories.Search
{
    /// <summary>
    /// How a plugin field's stored text is read when it is compared or sorted.
    /// </summary>
    /// <remarks>
    /// Plugin values are stored as text whatever their declared type, and are never rewritten
    /// (Specs/AdvancedSearch.md D6). A value that does not read as its type still matches by its
    /// text and counts for <c>has:</c>; it just takes no part in comparisons.
    /// </remarks>
    public enum PluginValueType
    {
        /// <summary>
        /// Words, matched by "contains", ignoring case.
        /// </summary>
        Text,

        /// <summary>
        /// A number in invariant form, such as <c>12.5</c>.
        /// </summary>
        Number,

        /// <summary>
        /// An ISO day, such as <c>2026-10-29</c>.
        /// </summary>
        Day,

        /// <summary>
        /// One of a select's options, ordered as declared.
        /// </summary>
        Option,
    }

    /// <summary>
    /// One field a plugin declared, where a card stores it: <c>PluginState[Section][Key]</c>.
    /// </summary>
    /// <param name="Section">The contributor key the plugin's values are stored under.</param>
    /// <param name="Key">The field's key within that section, as declared.</param>
    /// <param name="Type">How the stored text is read.</param>
    /// <param name="Options">A select's options as declared. Empty for every other type.</param>
    /// <param name="ProjectIds">The projects where the plugin is enabled. Everywhere else the field
    /// counts as empty, so a search shows nothing a disabled plugin's fields would not.</param>
    public sealed record PluginValueRef(
        string Section,
        string Key,
        PluginValueType Type,
        IReadOnlyList<string> Options,
        IReadOnlyCollection<long> ProjectIds)
    {
        /// <summary>
        /// Where an option ranks, ignoring case, for comparisons and sorting: the first one listed
        /// ranks highest, as a select listed most severe first reads. Null for text that is none of
        /// the options, such as one the plugin has since renamed.
        /// </summary>
        public int? Rank(string value)
        {
            for (var i = 0; i < Options.Count; i++)
            {
                if (string.Equals(Options[i], value, StringComparison.OrdinalIgnoreCase))
                {
                    return Options.Count - 1 - i;
                }
            }
            return null;
        }
    }
}
