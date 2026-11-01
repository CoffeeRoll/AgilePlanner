using AgilePlanner.ApiService.Repositories.Search;

namespace AgilePlanner.ApiService.Services.Search;

/// <summary>
/// One field a search can name, as the syntax spells it.
/// </summary>
/// <param name="Key">The key as written in a search, such as <c>assignee</c>. Matched ignoring case.</param>
/// <param name="Kind">What its values are, which decides how they are read and which operators apply.</param>
/// <param name="Field">The card field it tests, or null for <c>is:</c>, which expands into others.
/// <see cref="CardSearchField.Plugin"/> for a plugin's field.</param>
/// <param name="Sortable">Whether <c>sort:</c> accepts it.</param>
/// <param name="CanBeEmpty">Whether <c>has:</c> and the value <c>none</c> apply to it.</param>
public sealed record SearchFieldDefinition(
    string Key,
    SearchFieldKind Kind,
    CardSearchField? Field,
    bool Sortable,
    bool CanBeEmpty)
{
    /// <summary>
    /// The plugin that declares the field, or null for a core field.
    /// </summary>
    public PluginSearchField? Plugin { get; init; }
}
