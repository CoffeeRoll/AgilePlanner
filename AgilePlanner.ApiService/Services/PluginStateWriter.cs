using AgilePlanner.PluginSdk;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// The two rules governing what a plugin may put on a card, as pure functions.
/// </summary>
/// <remarks>
/// Extracted from CardService because these are the security-relevant half of the card plugin
/// state feature and were unreachable from a test: both were private members of a service with
/// fourteen constructor dependencies, so nothing exercised them. The merge decides whether one
/// plugin can destroy another's data, and the filter decides whether a caller can write keys no
/// plugin ever declared. Neither needs a database, a card, or a service to answer.
/// </remarks>
internal static class PluginStateWriter
{
    /// <summary>
    /// Merges values into a card's plugin state under one plugin's key, returning the new
    /// document. Null values remove that entry; every other plugin's section is left alone.
    /// </summary>
    internal static JsonDocument Merge(
        JsonDocument? current, string pluginKey, IReadOnlyDictionary<string, object?> values)
    {
        var root = current is null
            ? new JsonObject()
            : JsonNode.Parse(current.RootElement.GetRawText()) as JsonObject ?? new JsonObject();

        JsonObject section;
        if (root[pluginKey] is JsonObject existing)
        {
            root.Remove(pluginKey); // detach so it can be re-added below
            section = existing;
        }
        else
        {
            section = new JsonObject();
        }

        foreach (var pair in values)
        {
            if (pair.Value is null)
            {
                section.Remove(pair.Key);
            }
            else
            {
                section[pair.Key] = JsonSerializer.SerializeToNode(pair.Value);
            }
        }

        root[pluginKey] = section;
        return JsonDocument.Parse(root.ToJsonString());
    }

    /// <summary>
    /// Narrows submitted values to the fields a contributor actually declared, trimming them and
    /// turning blanks into nulls so that clearing a field in the editor removes it.
    /// </summary>
    /// <remarks>
    /// The card editor renders whatever a plugin declares, but nothing stops a caller posting
    /// keys it never advertised. Without this, plugin state would be an unbounded, unvalidated
    /// JSON store writable by any user who can edit a card.
    /// </remarks>
    internal static Dictionary<string, object?> AcceptDeclared(
        IEnumerable<CardFieldDefinition> declared, IReadOnlyDictionary<string, string?> submitted)
    {
        var known = declared.Select(f => f.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return submitted
            .Where(kv => known.Contains(kv.Key))
            .ToDictionary(
                kv => kv.Key,
                kv => (object?)(string.IsNullOrWhiteSpace(kv.Value) ? null : kv.Value.Trim()));
    }
}
