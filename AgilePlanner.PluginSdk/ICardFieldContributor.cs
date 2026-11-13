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
    /// Choices for a "select" field, in the order the editor lists them.
    /// </summary>
    public IReadOnlyList<string>? Options { get; init; }

    /// <summary>
    /// Whether a select's options are a scale, and which way they run. A search compares and
    /// sorts by it: with <see cref="OptionOrder.HighestFirst"/>, options Critical, High, Medium,
    /// Low make <c>severity:&gt;=high</c> mean High or Critical. Left at
    /// <see cref="OptionOrder.None"/>, the options are matched by value but never compared, as
    /// for an outcome such as Pending, Accepted, Rejected, which is not a scale.
    /// </summary>
    public OptionOrder OptionOrder { get; init; } = OptionOrder.None;

    /// <summary>
    /// Optional input placeholder.
    /// </summary>
    public string? Placeholder { get; init; }

    /// <summary>
    /// Whether the advanced search offers this field, as <c>{contributor key}.{field key}</c>.
    /// False keeps a field that means nothing to filter on, such as free-form notes, out of the
    /// search builder. Both keys must be identifiers (a letter, then letters, digits or
    /// underscores) for a search to name the field; one that is not is left out, with a warning
    /// at startup.
    /// </summary>
    public bool Searchable { get; init; } = true;
}

/// <summary>
/// Whether a select's options are a scale, and which way they run (<see cref="CardFieldDefinition.OptionOrder"/>).
/// </summary>
public enum OptionOrder
{
    /// <summary>
    /// Not a scale: options are matched by value, and sorted as listed, but not compared.
    /// </summary>
    None,

    /// <summary>
    /// The first option listed is the highest, as in Critical, High, Medium, Low.
    /// </summary>
    HighestFirst,

    /// <summary>
    /// The first option listed is the lowest, as in S, M, L, XL.
    /// </summary>
    LowestFirst,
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
