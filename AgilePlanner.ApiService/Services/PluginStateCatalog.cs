using AgilePlanner.ApiService.Resources;
using AgilePlanner.Dtos.Planner;
using AgilePlanner.PluginSdk;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Who owns a section of a card's plugin state, and whether this project can store it.
/// </summary>
/// <remarks>
/// A card's plugin state is namespaced by contributor key, which is what lets core carry it in an
/// export without understanding any of it. Putting it BACK needs two questions answered, and this
/// answers both: is there a contributor for this key that is installed and enabled here, and which
/// of the submitted fields did it actually declare (<see cref="PluginStateWriter.AcceptDeclared"/>,
/// the same filter the card editor's writes go through).
///
/// Deliberately keyed on <see cref="ICardFieldContributor"/> alone. A plugin that writes card state
/// from a lifecycle hook declares no fields, so there is nothing to filter an import against - and
/// hook data describes events that happened in THIS deployment, which importing would fabricate.
/// Such a key has no contributor here and its data is dropped, which is the right answer for both
/// reasons at once.
/// </remarks>
public class PluginStateCatalog(IEnumerable<ICardFieldContributor> _contributors, PluginGate _gate)
{
    /// <summary>
    /// The contributor for a key that is installed AND enabled for the project, or null.
    /// Both halves matter: a project admin turning a plugin off is as good a reason not to write
    /// its data as the plugin being absent.
    /// </summary>
    public ICardFieldContributor? Find(string key, long projectId) =>
        _contributors.FirstOrDefault(c =>
            string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase) &&
            _gate.IsEnabledForProject(c, projectId));

    /// <summary>
    /// Narrows one section of plugin state to the fields its contributor declared,
    /// ready for <see cref="PluginStateWriter.Merge"/>. An import is a client-supplied payload; it
    /// must not be a way around the rule that a plugin can only store what it advertised.
    /// </summary>
    public IReadOnlyDictionary<string, object?> AcceptDeclared(
        ICardFieldContributor contributor, IReadOnlyDictionary<string, string?> values) =>
        PluginStateWriter.AcceptDeclared(contributor.Fields, values);

    /// <summary>
    /// The plugin manifest for an export: everything that produced the data being exported, plus
    /// the contributors installed here that produced none.
    /// </summary>
    /// <remarks>
    /// <paramref name="keysWithData"/> can name a plugin this deployment does not have (the data
    /// came from somewhere else, or the plugin has since been removed). Those still get an entry,
    /// keyed by what the data says, because a manifest that silently omitted them would lose the
    /// only clue about what wrote them.
    ///
    /// <c>hasData</c> is what turns the list from noise into something actionable: it separates
    /// "this plugin was installed where the export came from" from "this plugin actually wrote
    /// something on these items".
    /// </remarks>
    public IReadOnlyList<ExportPluginDto> Describe(long projectId, IReadOnlyCollection<string> keysWithData)
    {
        var manifest = new List<ExportPluginDto>();
        var withData = new HashSet<string>(keysWithData, StringComparer.OrdinalIgnoreCase);

        foreach (var contributor in _contributors.Where(c => _gate.IsEnabledForProject(c, projectId)))
        {
            if (manifest.Any(p => string.Equals(p.Key, contributor.Key, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }
            var plugin = PluginCatalog.FindByAssembly(contributor.GetType().Assembly);
            manifest.Add(new ExportPluginDto
            {
                Key = contributor.Key,
                Name = plugin?.Name ?? contributor.DisplayName,
                Version = VersionOf(contributor),
                HasData = withData.Contains(contributor.Key),
            });
        }

        // Keys present in the data with nothing here to explain them. Named as the data names them:
        // an importer elsewhere can still be told what it is missing.
        foreach (var key in withData.Where(k =>
            !manifest.Any(p => string.Equals(p.Key, k, StringComparison.OrdinalIgnoreCase))))
        {
            manifest.Add(new ExportPluginDto { Key = key, Name = key, HasData = true });
        }

        return manifest.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// The version the plugin package was published at, read from the assembly that
    /// contributes the fields - the same source the installed-plugins list reports.
    /// </summary>
    private static string? VersionOf(ICardFieldContributor contributor) =>
        contributor.GetType().Assembly.GetName().Version?.ToString(3);
}
