namespace AgilePlanner.ApiService.Services.Search;

/// <summary>
/// What kind of value a search field holds, which decides how its values are read and which
/// operators it takes.
/// </summary>
public enum SearchFieldKind
{
    /// <summary>
    /// Words, matched by "contains", ignoring case.
    /// </summary>
    Text,

    /// <summary>
    /// A project, by key.
    /// </summary>
    Project,

    /// <summary>
    /// A card type, by name, built-in or custom.
    /// </summary>
    CardType,

    /// <summary>
    /// A workflow state, by name.
    /// </summary>
    State,

    /// <summary>
    /// A person: a username or email, or <c>me</c>.
    /// </summary>
    User,

    /// <summary>
    /// Priority: <c>veryLow</c> to <c>veryHigh</c>, or 1 to 5.
    /// </summary>
    Priority,

    /// <summary>
    /// A whole number.
    /// </summary>
    Number,

    /// <summary>
    /// A time in hours, stored as minutes.
    /// </summary>
    Hours,

    /// <summary>
    /// A sprint, by name, or <c>current</c>.
    /// </summary>
    Sprint,

    /// <summary>
    /// A card, by ref (<c>AGP-12</c>).
    /// </summary>
    CardRef,

    /// <summary>
    /// A tag, ignoring case.
    /// </summary>
    Tag,

    /// <summary>
    /// A calendar day stored at UTC midnight: start and due dates.
    /// </summary>
    CalendarDate,

    /// <summary>
    /// A moment in time: when a card was created, updated or completed.
    /// </summary>
    Instant,

    /// <summary>
    /// The <c>is:</c> shorthands, each a named condition.
    /// </summary>
    Is,

    /// <summary>
    /// One of a plugin's select options. Compared only when the plugin declares them a scale.
    /// </summary>
    Select,
}
