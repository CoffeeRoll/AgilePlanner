using AgilePlanner.ApiService.Repositories.Search;
using AgilePlanner.PluginSdk;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AgilePlanner.ApiService.Services.Search;

/// <summary>
/// The card fields plugins declare, as a search names them: <c>contributor.field</c>, such as
/// <c>triage.severity</c> (Specs/AdvancedSearch.md D4, Plugins).
/// </summary>
/// <remarks>
/// <para>
/// Read once, since a contributor's fields are fixed at startup. A field is left out, with a
/// warning, when a search could not name it: a contributor or field key that is not an
/// identifier, or a key another field already has. A field its plugin marks not searchable is left
/// out without one.
/// </para>
/// <para>
/// Only declared fields are here, so whatever else a lifecycle hook stores in plugin state stays
/// out of a search's reach.
/// </para>
/// </remarks>
public sealed partial class PluginSearchFields
{
    private readonly IReadOnlyList<SearchFieldDefinition> _fields;

    public PluginSearchFields(IEnumerable<ICardFieldContributor> contributors, ILogger<PluginSearchFields> logger)
    {
        var fields = new List<SearchFieldDefinition>();
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var contributor in contributors)
        {
            foreach (var declared in contributor.Fields.Where(f => f.Searchable))
            {
                var key = $"{contributor.Key}.{declared.Key}";
                if (!Identifier().IsMatch(contributor.Key) || !Identifier().IsMatch(declared.Key))
                {
                    logger.LogWarning(
                        "Card field {Key} ({Plugin}) is left out of search: its contributor and field keys must each be " +
                        "a letter followed by letters, digits or underscores.",
                        key, contributor.DisplayName);
                    continue;
                }
                if (!keys.Add(key))
                {
                    logger.LogWarning(
                        "Card field {Key} ({Plugin}) is left out of search: another plugin field already has that key.",
                        key, contributor.DisplayName);
                    continue;
                }
                fields.Add(Define(key, contributor, declared));
            }
        }
        _fields = fields;
    }

    /// <summary>
    /// Every plugin field a search could name, before any project is considered.
    /// </summary>
    public IReadOnlyList<SearchFieldDefinition> All => _fields;

    /// <summary>
    /// The fields a search over these projects can name: the core fields, and each plugin field
    /// whose plugin is enabled in at least one of them, with the projects it is enabled in.
    /// </summary>
    public SearchFieldSet For(IReadOnlyCollection<long> projectIds, IPluginGate gate)
    {
        var enabledIn = new Dictionary<ICardFieldContributor, List<long>>(ReferenceEqualityComparer.Instance);
        var plugins = new List<SearchFieldDefinition>();
        foreach (var field in _fields)
        {
            var plugin = field.Plugin!;
            if (!enabledIn.TryGetValue(plugin.Contributor, out var ids))
            {
                ids = projectIds.Where(id => gate.IsEnabledForProject(plugin.Contributor, id)).ToList();
                enabledIn[plugin.Contributor] = ids;
            }
            if (ids.Count > 0)
            {
                plugins.Add(field with { Field = Target(field.Kind, plugin, ids), Plugin = plugin with { ProjectIds = ids } });
            }
        }
        return new SearchFieldSet([.. SearchFields.All, .. plugins]);
    }

    /// <summary>
    /// A declared type as a search reads it. A type the SDK does not list reads as text, which every
    /// stored value is.
    /// </summary>
    private static SearchFieldDefinition Define(string key, ICardFieldContributor contributor, CardFieldDefinition declared)
    {
        var kind = declared.Type.ToLowerInvariant() switch
        {
            "number" => SearchFieldKind.Number,
            "date" => SearchFieldKind.CalendarDate,
            "select" => SearchFieldKind.Select,
            _ => SearchFieldKind.Text,
        };
        var plugin = new PluginSearchField(contributor, declared);
        return new SearchFieldDefinition(key, kind, Target(kind, plugin, []), Sortable: kind != SearchFieldKind.Text, CanBeEmpty: true)
        {
            Plugin = plugin,
        };
    }

    /// <summary>
    /// Where the field is stored and how its text reads, applying in these projects.
    /// </summary>
    private static PluginField Target(SearchFieldKind kind, PluginSearchField plugin, IReadOnlyCollection<long> projectIds) => new(
        plugin.Contributor.Key,
        plugin.Declared.Key,
        kind switch
        {
            SearchFieldKind.Number => PluginValueType.Number,
            SearchFieldKind.CalendarDate => PluginValueType.Day,
            SearchFieldKind.Select => PluginValueType.Option,
            _ => PluginValueType.Text,
        },
        RankOrder(plugin.Declared),
        projectIds);

    /// <summary>
    /// A select's options lowest first. One that is not a scale is ranked as listed, which is only
    /// ever used to sort it, as the editor lists it; comparisons are not offered for it.
    /// </summary>
    private static IReadOnlyList<string> RankOrder(CardFieldDefinition declared)
    {
        var options = declared.Options ?? [];
        return declared.OptionOrder == OptionOrder.HighestFirst ? [.. options.Reverse()] : options;
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]*$")]
    private static partial Regex Identifier();
}
