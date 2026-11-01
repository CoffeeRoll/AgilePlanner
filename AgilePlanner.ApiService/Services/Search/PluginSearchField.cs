using AgilePlanner.PluginSdk;
using System.Collections.Generic;

namespace AgilePlanner.ApiService.Services.Search;

/// <summary>
/// Where a plugin's search field comes from, and where it applies.
/// </summary>
/// <param name="Contributor">The plugin's contributor, which the plugin gate is asked about. Its key
/// is the section of a card's plugin state the values are stored under.</param>
/// <param name="Declared">The field as the plugin declared it: its key, label, type and options.</param>
public sealed record PluginSearchField(ICardFieldContributor Contributor, CardFieldDefinition Declared)
{
    /// <summary>
    /// The projects, of those a search reads, where the plugin is enabled. Filled in for each search
    /// by <see cref="PluginSearchFields.For"/>.
    /// </summary>
    public IReadOnlyCollection<long> ProjectIds { get; init; } = [];

    /// <summary>
    /// The package whose catalog has the field's label in the reader's language: the contributor's
    /// assembly, which is named for its package.
    /// </summary>
    public string Package => Contributor.GetType().Assembly.GetName().Name ?? string.Empty;
}
