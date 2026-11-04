using AgilePlanner.ApiService.Repositories.Search;
using AgilePlanner.PluginSdk;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AgilePlanner.ApiService.Services.Search;

/// <summary>
/// Every field the search syntax can name, and the operators each one takes
/// (Specs/AdvancedSearch.md D4).
/// </summary>
/// <remarks>
/// Keys are stable English identifiers, never translated, so a link or a saved search means the
/// same thing in every locale (D11). Plugin fields are not listed here: <see cref="PluginSearchFields"/>
/// adds them for each search, keyed <c>contributor.field</c>. No core key contains a dot, so the two
/// can never collide.
/// </remarks>
public static class SearchFields
{
    /// <summary>
    /// The key bare words and phrases are a clause on.
    /// </summary>
    public const string TextKey = "text";

    public const string IsKey = "is";

    public static IReadOnlyList<SearchFieldDefinition> All { get; } =
    [
        new(TextKey, SearchFieldKind.Text, CardSearchField.Text, Sortable: false, CanBeEmpty: false),
        new("ref", SearchFieldKind.CardRef, CardSearchField.Ref, Sortable: true, CanBeEmpty: false),
        new("project", SearchFieldKind.Project, CardSearchField.Project, Sortable: false, CanBeEmpty: false),
        new("type", SearchFieldKind.CardType, CardSearchField.Type, Sortable: true, CanBeEmpty: false),
        new("state", SearchFieldKind.State, CardSearchField.State, Sortable: true, CanBeEmpty: false),
        new("assignee", SearchFieldKind.User, CardSearchField.Assignee, Sortable: true, CanBeEmpty: true),
        new("creator", SearchFieldKind.User, CardSearchField.Creator, Sortable: false, CanBeEmpty: false),
        new("priority", SearchFieldKind.Priority, CardSearchField.Priority, Sortable: true, CanBeEmpty: true),
        new("points", SearchFieldKind.Number, CardSearchField.Points, Sortable: true, CanBeEmpty: true),
        new("estimate", SearchFieldKind.Hours, CardSearchField.Estimate, Sortable: true, CanBeEmpty: true),
        new("spent", SearchFieldKind.Hours, CardSearchField.Spent, Sortable: true, CanBeEmpty: true),
        new("sprint", SearchFieldKind.Sprint, CardSearchField.Sprint, Sortable: false, CanBeEmpty: true),
        new("epic", SearchFieldKind.CardRef, CardSearchField.Epic, Sortable: false, CanBeEmpty: true),
        new("parent", SearchFieldKind.CardRef, CardSearchField.Parent, Sortable: false, CanBeEmpty: true),
        new("programEpic", SearchFieldKind.CardRef, CardSearchField.ProgramEpic, Sortable: false, CanBeEmpty: true),
        new("tag", SearchFieldKind.Tag, CardSearchField.Tag, Sortable: false, CanBeEmpty: true),
        new("start", SearchFieldKind.CalendarDate, CardSearchField.Start, Sortable: true, CanBeEmpty: true),
        new("due", SearchFieldKind.CalendarDate, CardSearchField.Due, Sortable: true, CanBeEmpty: true),
        new("created", SearchFieldKind.Instant, CardSearchField.Created, Sortable: true, CanBeEmpty: false),
        new("updated", SearchFieldKind.Instant, CardSearchField.Updated, Sortable: true, CanBeEmpty: false),
        new("completed", SearchFieldKind.Instant, CardSearchField.Completed, Sortable: true, CanBeEmpty: true),
        new("title", SearchFieldKind.Text, CardSearchField.Title, Sortable: true, CanBeEmpty: false),
        new("description", SearchFieldKind.Text, CardSearchField.Description, Sortable: false, CanBeEmpty: true),
        new("blockedReason", SearchFieldKind.Text, CardSearchField.BlockedReason, Sortable: false, CanBeEmpty: true),
        new("comment", SearchFieldKind.Text, CardSearchField.Comment, Sortable: false, CanBeEmpty: true),
        new("linked", SearchFieldKind.CardRef, CardSearchField.Linked, Sortable: false, CanBeEmpty: true),
        new(IsKey, SearchFieldKind.Is, Field: null, Sortable: false, CanBeEmpty: false),
    ];

    /// <summary>
    /// The <c>is:</c> shorthands (D2), each a named condition the search service expands.
    /// </summary>
    public static IReadOnlyList<string> IsValues { get; } =
        ["open", "closed", "blocked", "flagged", "overdue", "unestimated"];

    /// <summary>
    /// The priorities by name, lowest first, as the syntax writes them.
    /// </summary>
    public static IReadOnlyList<string> PriorityValues { get; } = ["veryLow", "low", "medium", "high", "veryHigh"];

    /// <summary>
    /// Every value a field with a fixed set can take. Empty for a field whose values are data.
    /// </summary>
    public static IReadOnlyList<string> FixedValues(SearchFieldDefinition field) => field.Kind switch
    {
        SearchFieldKind.Is => IsValues,
        SearchFieldKind.Priority => PriorityValues,
        SearchFieldKind.Select => field.Plugin?.Declared.Options ?? [],
        _ => [],
    };

    /// <summary>
    /// The keywords a field takes as values: <c>me</c> for people, <c>current</c> for sprints,
    /// <c>today</c> for dates, and <c>none</c> for the empty value wherever that can be asked for,
    /// unless a select has an option of that name, which it then means instead.
    /// </summary>
    public static IReadOnlyList<string> Keywords(SearchFieldDefinition field)
    {
        List<string> keywords = field.Kind switch
        {
            SearchFieldKind.User => ["me"],
            SearchFieldKind.Sprint => ["current"],
            SearchFieldKind.CalendarDate or SearchFieldKind.Instant => ["today"],
            _ => [],
        };
        if (field.CanBeEmpty && OperatorsFor(field).Contains(SearchOperator.In) && !IsOption(field, "none"))
        {
            keywords.Add("none");
        }
        return keywords;
    }

    /// <summary>
    /// Whether a value is one of a field's fixed values, ignoring case.
    /// </summary>
    public static bool IsOption(SearchFieldDefinition field, string value) =>
        FixedValues(field).Contains(value, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a field's values are data the caller can read, which GET search/values suggests.
    /// </summary>
    public static bool IsSuggested(SearchFieldDefinition field) => field.Kind
        is SearchFieldKind.Project
        or SearchFieldKind.CardType
        or SearchFieldKind.State
        or SearchFieldKind.User
        or SearchFieldKind.Sprint
        or SearchFieldKind.CardRef
        or SearchFieldKind.Tag;

    /// <summary>
    /// The core field a key names, ignoring case, or null. A search names plugin fields too, through
    /// its <see cref="SearchFieldSet"/>.
    /// </summary>
    public static SearchFieldDefinition? Find(string key) => SearchFieldSet.Core.Find(key);

    /// <summary>
    /// The operators a field takes. Comparisons apply to ordered values; <c>has</c> to fields that
    /// can be empty.
    /// </summary>
    public static IReadOnlySet<SearchOperator> OperatorsFor(SearchFieldDefinition field)
    {
        HashSet<SearchOperator> ops = field.Kind switch
        {
            SearchFieldKind.Text => [SearchOperator.Contains],
            // A select compares only when its plugin says its options are a scale.
            SearchFieldKind.Select when field.Plugin?.Declared.OptionOrder is not (OptionOrder.HighestFirst or OptionOrder.LowestFirst) =>
                [SearchOperator.In],
            SearchFieldKind.Priority or SearchFieldKind.Number or SearchFieldKind.Hours
                or SearchFieldKind.CalendarDate or SearchFieldKind.Instant or SearchFieldKind.Select =>
                [
                    SearchOperator.In,
                    SearchOperator.GreaterThan,
                    SearchOperator.GreaterOrEqual,
                    SearchOperator.LessThan,
                    SearchOperator.LessOrEqual,
                    SearchOperator.Between,
                ],
            _ => [SearchOperator.In],
        };
        if (field.CanBeEmpty)
        {
            ops.Add(SearchOperator.Has);
        }
        return ops;
    }

    /// <summary>
    /// The operator a bare <c>field:value</c> means: contains for text, equals for everything else.
    /// </summary>
    public static SearchOperator DefaultOperator(SearchFieldDefinition field) =>
        field.Kind == SearchFieldKind.Text ? SearchOperator.Contains : SearchOperator.In;

}
