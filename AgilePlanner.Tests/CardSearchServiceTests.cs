using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Repositories.Search;
using AgilePlanner.ApiService.Services.Search;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.Dtos.Search;

namespace AgilePlanner.Tests;

/// <summary>
/// POST cards/search as a service: a request in, a page of enriched results and the search as it
/// was understood out (Specs/AdvancedSearch.md D5).
/// </summary>
public class CardSearchServiceTests : IDisposable
{
    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public CardSearchServiceTests()
    {
        CardSearchWorld.Seed(_db);
    }

    public void Dispose() => _db.Dispose();

    private CardSearchService Service() => new(CardSearchWorld.Resolver(_db), CardServiceHarness.Build(_db));

    private Task<CardSearchResultDto> Search(CardSearchRequestDto request, IReadOnlyCollection<long>? scope = null) =>
        Service().SearchAsync(request, CardSearchWorld.Alice, scope ?? CardSearchWorld.Readable);

    [Fact]
    public async Task Returns_enriched_results_and_the_search_as_it_was_understood()
    {
        var result = await Search(new CardSearchRequestDto { Query = "Type:Bug  assignee:me sort:-priority" });

        Assert.Equal(2, result.Total);
        Assert.Equal(["APOL-1", "AGP-2"], result.Items.Select(c => $"{c.ProjectKey}-{c.Number}"));
        Assert.Equal("type:Bug assignee:me sort:-priority", result.Query);
        Assert.Equal(["type", "assignee"], result.Filter.All.Select(n => n.Field));
    }

    [Fact]
    public async Task Takes_the_same_search_as_a_filter()
    {
        var result = await Search(new CardSearchRequestDto
        {
            Filter = new SearchFilterDto
            {
                All = [new SearchNodeDto { Field = "type", Op = "in", Values = ["bug"] }],
                Sort = [new SearchSortDto { Field = "ref" }],
            },
        });

        Assert.Equal(["AGP-2", "APOL-1"], result.Items.Select(c => $"{c.ProjectKey}-{c.Number}"));
        Assert.Equal("type:bug sort:ref", result.Query);
    }

    [Fact]
    public async Task Refuses_text_and_a_filter_together()
    {
        var error = await Assert.ThrowsAsync<ApiErrorException>(() => Search(new CardSearchRequestDto
        {
            Query = "type:bug",
            Filter = new SearchFilterDto(),
        }));

        Assert.Equal("search.queryAndFilter", error.Error.Code);
    }

    [Fact]
    public async Task Reads_today_in_the_time_zone_sent_and_refuses_one_it_does_not_know()
    {
        Assert.Equal(1, (await Search(new CardSearchRequestDto
        {
            Query = "created:2026-10-30 creator:bob",
            TimeZone = "America/Los_Angeles",
        })).Total);

        var error = await Assert.ThrowsAsync<ApiErrorException>(() =>
            Search(new CardSearchRequestDto { Query = "is:open", TimeZone = "Mars/Olympus_Mons" }));
        Assert.Equal("search.unknownTimeZone", error.Error.Code);
    }

    [Fact]
    public async Task Pages_within_limits()
    {
        var page = await Search(new CardSearchRequestDto { Query = "sort:ref", Offset = 3, Limit = 1 });
        Assert.Equal(5, page.Total);
        Assert.Equal(["AGP-4"], page.Items.Select(c => $"{c.ProjectKey}-{c.Number}"));

        var clamped = await Search(new CardSearchRequestDto { Query = "", Offset = -5, Limit = 100_000 });
        Assert.Equal(5, clamped.Items.Count);
    }

    /// <summary>
    /// What the export runs: the same search, read the same way, but left for the caller to run.
    /// </summary>
    [Fact]
    public async Task Prepares_a_search_without_running_it()
    {
        var search = await Service().PrepareAsync("type:bug assignee:me sort:ref", null, CardSearchWorld.Alice, [1]);

        Assert.Equal([1L], search.ProjectIds);
        Assert.Equal([new CardSortKey(CardSearchField.Ref, Descending: false)], search.Sort);
        var (_, items) = await new CardRepository(_db).QueryAsync(search);
        Assert.Equal(["AGP-2"], items.Select(CardSearchWorld.Ref));
    }

    [Fact]
    public async Task Preparing_refuses_what_a_search_would()
    {
        var unknown = await Assert.ThrowsAsync<ApiErrorException>(
            () => Service().PrepareAsync("asignee:me", null, CardSearchWorld.Alice, [1]));
        var zone = await Assert.ThrowsAsync<ApiErrorException>(
            () => Service().PrepareAsync("due:today", "Not/AZone", CardSearchWorld.Alice, [1]));

        Assert.Equal("search.unknownFieldSuggestion", unknown.Error.Code);
        Assert.Equal("search.unknownTimeZone", zone.Error.Code);
    }

    /// <summary>
    /// A caller with no readable projects - no profile yet, or no memberships - gets nothing, and
    /// the search is still checked.
    /// </summary>
    [Fact]
    public async Task An_empty_scope_finds_nothing()
    {
        Assert.Equal(0, (await Search(new CardSearchRequestDto { Query = "is:open" }, scope: [])).Total);
        await Assert.ThrowsAsync<ApiErrorException>(() => Search(new CardSearchRequestDto { Query = "zzz:1" }, scope: []));
    }
}
