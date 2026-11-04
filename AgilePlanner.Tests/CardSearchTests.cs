using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Services.Search;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.Dtos.Search;

namespace AgilePlanner.Tests;

/// <summary>
/// A search from text to results: every field the syntax names, resolved and run against cards
/// (Specs/AdvancedSearch.md D4, D5).
/// </summary>
/// <remarks>
/// <para>
/// One small world of cards, built so that each field has a card that matches it and one that
/// does not. Projects AGP and APOL are readable; SEC is not, and nothing in it may ever appear, or
/// be confirmed to exist, whatever the search says.
/// </para>
/// <para>
/// These run on the in-memory provider, which evaluates the compiled expressions in .NET. That
/// proves what each condition means. Whether PostgreSQL can run them is a separate question,
/// answered by <see cref="CardSearchPostgresTests"/>.
/// </para>
/// </remarks>
public class CardSearchTests : IDisposable
{

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public CardSearchTests()
    {
        CardSearchWorld.Seed(_db);
    }

    public void Dispose() => _db.Dispose();

    private Task<string[]> Refs(string text, TimeZoneInfo? zone = null) =>
        CardSearchWorld.SearchAsync(_db, text, zone);

    private async Task Matches(string text, params string[] expected) =>
        Assert.Equal(expected.Order(), (await Refs(text)).Order());

    // ------------------------------------------------------------------ every field

    [Theory]
    [MemberData(nameof(CardSearchWorld.Cases), MemberType = typeof(CardSearchWorld))]
    public async Task Each_field_matches_what_it_names(string text, string[] expected) =>
        await Matches(text, expected);

    // ------------------------------------------------------------------ what may be seen

    /// <summary>
    /// The unreadable project's card matches all of these, and appears for none of them.
    /// </summary>
    [Theory]
    [InlineData("secret")]
    [InlineData("assignee:me type:bug title:secret")]
    [InlineData("deleted")]
    public async Task Nothing_outside_the_scope_or_deleted_ever_appears(string text) =>
        Assert.Empty(await Refs(text));

    /// <summary>
    /// A name or ref in a project the caller cannot read is "unknown", the same answer as for one
    /// that does not exist, so an error never confirms what is there.
    /// </summary>
    [Theory]
    [InlineData("project:SEC")]
    [InlineData("epic:SEC-1")]
    [InlineData("epic:AGP-99")]
    [InlineData("assignee:nobody")]
    [InlineData("sprint:nope")]
    [InlineData("type:spike")]
    public async Task Names_that_match_nothing_readable_are_unknown(string text)
    {
        var error = (await Assert.ThrowsAsync<ApiErrorException>(() => Refs(text))).Error;

        Assert.Equal("search.unknownValue", error.Code);
        Assert.Equal(0, error.Args["at"]);
    }

    [Theory]
    [InlineData("due:someday")]
    [InlineData("due:2026-13-01")]
    [InlineData("is:weird")]
    [InlineData("priority:urgent")]
    [InlineData("points:-1")]
    [InlineData("estimate:lots")]
    [InlineData("epic:not-a-ref")]
    [InlineData("triage.score:>lots")]
    [InlineData("triage.dueBy:<someday")]
    [InlineData("triage.severity:>=legacy")]
    public async Task Values_of_the_wrong_kind_are_invalid(string text) =>
        Assert.Equal("search.invalidValue", (await Assert.ThrowsAsync<ApiErrorException>(() => Refs(text))).Error.Code);

    /// <summary>
    /// A select its plugin does not call a scale, such as an outcome, is matched but never compared.
    /// </summary>
    [Theory]
    [InlineData("triage.outcome:>=accepted")]
    [InlineData("triage.outcome:pending..duplicate")]
    public async Task A_select_that_is_not_a_scale_is_not_compared(string text) =>
        Assert.Equal("search.operatorNotAllowed", (await Assert.ThrowsAsync<ApiErrorException>(() => Refs(text))).Error.Code);

    /// <summary>
    /// Only what a plugin declares, and lets a search name, is a field: a key a hook stored on its
    /// own stays out of reach, and so does a field the plugin keeps out of search.
    /// </summary>
    [Theory]
    [InlineData("triage.internal:x")]
    [InlineData("triage.private:x")]
    [InlineData("other.severity:critical")]
    public async Task Plugin_keys_nothing_declares_for_search_are_unknown(string text) =>
        Assert.Equal("search.unknownField", (await Assert.ThrowsAsync<ApiErrorException>(() => Refs(text))).Error.Code);

    // ------------------------------------------------------------------ order

    [Theory]
    [MemberData(nameof(CardSearchWorld.SortCases), MemberType = typeof(CardSearchWorld))]
    public async Task Sorts_by_every_key_in_turn_with_empty_values_last(string text, string[] expected) =>
        Assert.Equal(expected, await Refs(text));

    /// <summary>
    /// The registry says which keys sort, and each field says how. A key marked sortable whose field
    /// has no order would fail the first time someone sorted by it.
    /// </summary>
    [Theory]
    [MemberData(nameof(CardSearchWorld.SortableKeys), MemberType = typeof(CardSearchWorld))]
    public async Task Every_sortable_key_sorts_both_ways_and_keeps_every_card(string key)
    {
        var all = (await Refs("")).Order();

        Assert.Equal(all, (await Refs($"sort:{key}")).Order());
        Assert.Equal(all, (await Refs($"sort:-{key}")).Order());
    }

    // ------------------------------------------------------------------ time

    /// <summary>
    /// "Today" for a moment in time is today where the person searching is. At noon UTC on 30
    /// October it is still early morning on the 30th in Los Angeles, and AGP-4, created at 03:00 UTC,
    /// was created there on the 29th.
    /// </summary>
    [Fact]
    public async Task Today_means_today_where_the_searcher_is()
    {
        var losAngeles = TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles");

        Assert.Equal(["AGP-4", "APOL-1"], (await Refs("created:today")).Order());
        Assert.Equal(["APOL-1"], await Refs("created:today", losAngeles));
    }

    // ------------------------------------------------------------------ filters sent as data

    private async Task<ResolvedSearch> Resolve(params SearchNodeDto[] nodes) =>
        await CardSearchWorld.Resolver(_db).ResolveAsync(
            new SearchFilterDto { All = [.. nodes] }, spans: null, CardSearchWorld.Scope());

    private static SearchNodeDto Clause(string? field, string? op, params string[] values) =>
        new() { Field = field, Op = op, Values = [.. values] };

    private static SearchNodeDto Group(params SearchNodeDto[][] alternatives) =>
        new() { Any = [.. alternatives.Select(a => new SearchAlternativeDto { All = [.. a] })] };

    /// <summary>
    /// A client building filters is held to everything the parser holds typed text to.
    /// </summary>
    [Fact]
    public async Task A_filter_sent_as_data_is_checked_as_text_would_be()
    {
        async Task<string> Code(params SearchNodeDto[] nodes) =>
            (await Assert.ThrowsAsync<ApiErrorException>(() => Resolve(nodes))).Error.Code;

        Assert.Equal("search.tooDeep", await Code(Group([Group([Clause("type", "in", "bug")], [Clause("type", "in", "story")])], [Clause("is", "in", "open")])));
        Assert.Equal("search.emptyGroup", await Code(Group()));
        Assert.Equal("search.incompleteClause", await Code(Clause("points", "between", "1")));
        Assert.Equal("search.incompleteClause", await Code(Clause(null, "in", "x")));
        Assert.Equal("search.operatorNotAllowed", await Code(Clause("type", "eq", "bug")));
        Assert.Equal("search.operatorNotAllowed", await Code(Clause("title", "in", "x")));
        Assert.Equal("search.unknownField", await Code(Clause("zzz", "in", "x")));
        Assert.Equal("search.emptyValue", await Code(Clause("type", "in", " ")));
        Assert.Equal(-1, (await Assert.ThrowsAsync<ApiErrorException>(() => Resolve(Clause("project", "in", "SEC")))).Error.Args["at"]);
    }

    [Fact]
    public async Task A_filter_comes_back_with_its_keys_and_operators_made_canonical()
    {
        var resolved = await Resolve(Clause("PROGRAMEPIC", "IN", "none"), Clause("title", null, "login"));

        Assert.Equal("programEpic:none title:login", SearchQueryFormatter.Format(resolved.Filter));
    }

    [Fact]
    public async Task An_empty_search_has_no_condition_and_the_default_order()
    {
        var resolved = await Resolve();

        Assert.Null(resolved.Where);
        Assert.Empty(resolved.Sort);
    }
}
