using System.Collections.Generic;

namespace AgilePlanner.PluginSdk;

/// <summary>
/// A custom card field a plugin contributes to the card editor.
/// </summary>
public sealed class CardFieldDefinition
{
    /// <summary>
    /// Stable field key; the value is stored in the card's plugin state under
    /// <c>{contributor key}.{field key}</c>.
    /// </summary>
    public required string Key { get; init; }

    /// <summary>
    /// Label shown in the card editor.
    /// </summary>
    public required string Label { get; init; }

    /// <summary>
    /// Input type: "text" (default), "number", "date", or "select".
    /// </summary>
    public string Type { get; init; } = "text";

    /// <summary>
    /// Choices for a "select" field.
    /// </summary>
    public IReadOnlyList<string>? Options { get; init; }

    /// <summary>
    /// Optional input placeholder.
    /// </summary>
    public string? Placeholder { get; init; }
}

/// <summary>
/// Optional plugin capability: contribute extra fields to work items. The card editor renders
/// the fields generically (no frontend plugin code needed) and stores their values in the
/// card's plugin state, namespaced by <see cref="Key"/> - the core Card schema is untouched.
/// The host advertises fields per project through the plugin gate, so disabling a plugin
/// hides its fields (stored values are kept, just no longer shown).
/// </summary>
public interface ICardFieldContributor
{
    /// <summary>
    /// Stable key, conventionally matching the plugin ("myplugin"). Namespaces the
    /// stored values and groups the fields in the editor.
    /// </summary>
    string Key { get; }

    /// <summary>
    /// Section heading in the card editor ("My tool").
    /// </summary>
    string DisplayName { get; }

    /// <summary>
    /// The contributed fields. Static per contributor - computed once at startup.
    /// </summary>
    IReadOnlyList<CardFieldDefinition> Fields { get; }
}
