using AgilePlanner.Dtos.Planner;
using System.Collections.Generic;

namespace AgilePlanner.Dtos.Search
{
    /// <summary>
    /// A search for work items (POST cards/search): the text a person typed, or the filter a
    /// builder produced, never both (Specs/AdvancedSearch.md).
    /// </summary>
    public class CardSearchRequestDto
    {
        /// <summary>
        /// The search syntax, such as <c>type:bug assignee:me is:open</c>. Null or empty matches
        /// everything in scope.
        /// </summary>
        public string? Query { get; set; }

        /// <summary>
        /// The same search as a structured filter, for callers that build one rather than type it.
        /// </summary>
        public SearchFilterDto? Filter { get; set; }

        /// <summary>
        /// One project to search, which the caller must be able to read. Null searches every
        /// project they can.
        /// </summary>
        public long? ProjectId { get; set; }

        /// <summary>
        /// The IANA time zone "today" and relative dates mean, such as <c>Europe/Berlin</c>. Null
        /// means UTC.
        /// </summary>
        public string? TimeZone { get; set; }

        public int Offset { get; set; }

        /// <summary>
        /// Results per page, from 1 to 100.
        /// </summary>
        public int Limit { get; set; } = 50;
    }

    /// <summary>
    /// A search as data: what must hold, and the order to show the results in.
    /// </summary>
    /// <remarks>
    /// The text syntax and this are two spellings of one search, and each converts to the other
    /// without loss. That is why grouping goes one level deep: every filter of this shape can be
    /// shown as a row of chips.
    /// </remarks>
    public class SearchFilterDto
    {
        /// <summary>
        /// Every node must hold. Empty matches everything.
        /// </summary>
        public List<SearchNodeDto> All { get; set; } = new();

        public List<SearchSortDto> Sort { get; set; } = new();
    }

    /// <summary>
    /// One node of a filter: a clause (a field, an operator and values), or an "any of" group.
    /// </summary>
    /// <remarks>
    /// A node is a clause when <see cref="Field"/> is set, and a group when <see cref="Any"/> is.
    /// Free text is a clause on the field <c>text</c>.
    /// </remarks>
    public class SearchNodeDto
    {
        /// <summary>
        /// The field's key, such as <c>assignee</c> or <c>due</c>.
        /// </summary>
        public string? Field { get; set; }

        /// <summary>
        /// <c>in</c>, <c>contains</c>, <c>gt</c>, <c>gte</c>, <c>lt</c>, <c>lte</c>, <c>between</c>
        /// or <c>has</c>.
        /// </summary>
        public string? Op { get; set; }

        /// <summary>
        /// The values, as typed: names, refs, ISO dates, or keywords such as <c>me</c>, <c>none</c>,
        /// <c>current</c> and <c>today</c>. Alternatives for <c>in</c> and <c>contains</c>; two for
        /// <c>between</c>; one for a comparison; none for <c>has</c>.
        /// </summary>
        public List<string> Values { get; set; } = new();

        /// <summary>
        /// The clause must NOT hold.
        /// </summary>
        public bool Negate { get; set; }

        /// <summary>
        /// For a group: the alternatives, at least one of which must hold.
        /// </summary>
        public List<SearchAlternativeDto>? Any { get; set; }
    }

    /// <summary>
    /// One alternative of an "any of" group: clauses that must all hold. Groups do not nest.
    /// </summary>
    public class SearchAlternativeDto
    {
        public List<SearchNodeDto> All { get; set; } = new();
    }

    /// <summary>
    /// One sort key.
    /// </summary>
    public class SearchSortDto
    {
        /// <summary>
        /// The field's key, such as <c>priority</c>.
        /// </summary>
        public string Field { get; set; } = string.Empty;

        public bool Desc { get; set; }
    }

    /// <summary>
    /// One page of search results, with the search as the server understood it.
    /// </summary>
    public class CardSearchResultDto
    {
        /// <summary>
        /// Every match, before paging.
        /// </summary>
        public int Total { get; set; }

        public List<CardDto> Items { get; set; } = new();

        /// <summary>
        /// The search in canonical text form, which a query bar can show as typed.
        /// </summary>
        public string Query { get; set; } = string.Empty;

        /// <summary>
        /// The search as a filter, which a builder can show as chips.
        /// </summary>
        public SearchFilterDto Filter { get; set; } = new();
    }

    /// <summary>
    /// One field a search can name (GET search/fields), with what a builder needs to offer it.
    /// </summary>
    public class SearchFieldDto
    {
        /// <summary>
        /// The key as written in a search, such as <c>assignee</c>. A stable English identifier,
        /// so a client labels it from its own catalog.
        /// </summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>
        /// What its values are, which decides the value picker: <c>text</c>, <c>project</c>,
        /// <c>cardType</c>, <c>state</c>, <c>user</c>, <c>priority</c>, <c>number</c>,
        /// <c>hours</c>, <c>sprint</c>, <c>cardRef</c>, <c>tag</c>, <c>calendarDate</c>,
        /// <c>instant</c>, <c>is</c>, or <c>select</c> for a plugin's options.
        /// </summary>
        public string Kind { get; set; } = string.Empty;

        /// <summary>
        /// The operators it takes, by name (<c>in</c>, <c>gte</c>, <c>has</c>...).
        /// </summary>
        public List<string> Operators { get; set; } = new();

        /// <summary>
        /// Whether <c>sort:</c> accepts it.
        /// </summary>
        public bool Sortable { get; set; }

        /// <summary>
        /// Every value it can take, for a field with a fixed set (<c>is</c>, <c>priority</c>, a
        /// plugin's select). Empty for a field whose values are data.
        /// </summary>
        public List<string> Values { get; set; } = new();

        /// <summary>
        /// The keywords it accepts as values, such as <c>me</c>, <c>none</c>, <c>current</c> or
        /// <c>today</c>.
        /// </summary>
        public List<string> Keywords { get; set; } = new();

        /// <summary>
        /// Whether GET search/values suggests values for it from the data.
        /// </summary>
        public bool Suggested { get; set; }

        /// <summary>
        /// The plugin that declares the field, keyed <c>contributor.field</c>, or null for a core
        /// field. A client labels a plugin's field from the plugin's own catalog.
        /// </summary>
        public SearchFieldPluginDto? Plugin { get; set; }
    }

    /// <summary>
    /// Where a plugin's search field comes from, and where it applies.
    /// </summary>
    public class SearchFieldPluginDto
    {
        /// <summary>
        /// The contributor key: the part of the field's key before the dot, and the section of a
        /// card's plugin state its values are stored under.
        /// </summary>
        public string Provider { get; set; } = string.Empty;

        /// <summary>
        /// The plugin's display name, which heads its fields in a builder.
        /// </summary>
        public string ProviderName { get; set; } = string.Empty;

        /// <summary>
        /// The plugin's package id, whose catalog has the heading and the field's label in the
        /// reader's language, under <c>fields</c>, as for the card editor.
        /// </summary>
        public string Package { get; set; } = string.Empty;

        /// <summary>
        /// The field's label as the plugin declared it, for when its catalog has none.
        /// </summary>
        public string Label { get; set; } = string.Empty;

        /// <summary>
        /// The projects, of those asked about, where the plugin is enabled. Everywhere else the
        /// field counts as empty, in a search and in a results column.
        /// </summary>
        public List<long> ProjectIds { get; set; } = new();
    }

    /// <summary>
    /// A value a field could take, suggested from the data the caller can read (GET search/values).
    /// </summary>
    public class SearchValueDto
    {
        /// <summary>
        /// The value as a search writes it: a project key, a username, a sprint name, a ref.
        /// </summary>
        public string Value { get; set; } = string.Empty;

        /// <summary>
        /// What it names, where that is more than the value: a project's name, a person's full
        /// name, a card's title.
        /// </summary>
        public string? Detail { get; set; }
    }
}
