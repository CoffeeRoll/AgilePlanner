using AgilePlanner.ApiService.Profiles;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Repositories.Search;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AutoMapper;

namespace AgilePlanner.Tests;

/// <summary>
/// The flat filter the search page, export and plugins send, as a search for the one engine.
/// </summary>
/// <remarks>
/// GET cards/query, the export's search scope and the plugin data surface all predate POST
/// cards/search, and run on it now. These pin that each filter kept the meaning it had: if one
/// drifted, the search page would quietly start finding different cards for the same filters.
/// </remarks>
public class CardQueryProfileTests : IDisposable
{
    private static MapperConfiguration Configuration() => new(c => c.AddProfile<CardQueryProfile>());

    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public CardQueryProfileTests()
    {
        CardSearchWorld.Seed(_db);
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public void TheConfigurationIsValid() => Configuration().AssertConfigurationIsValid();

    [Fact]
    public void Each_filter_becomes_one_condition_and_the_sort_one_key()
    {
        var search = Configuration().CreateMapper().Map<CardSearch>(new CardQuery
        {
            ProjectIds = [1, 2],
            Term = "login",
            TypeId = 1,
            State = " In progress ",
            AssignedUserId = CardSearchWorld.Alice,
            Tag = "regression",
            Sort = "due",
            Descending = false,
            Offset = 10,
            Limit = 20,
        });

        Assert.Equal([1L, 2L], search.ProjectIds);
        Assert.Equal((10, 20), (search.Offset, search.Limit));
        var all = Assert.IsType<AllCondition>(search.Where).Conditions.Cast<FieldCondition>().ToList();
        Assert.Equal(
            [CardSearchField.Text, CardSearchField.Type, CardSearchField.State, CardSearchField.Assignee, CardSearchField.Tag],
            all.Select(c => c.Field));
        Assert.Equal("In progress", all[2].Values.Single());
        Assert.Equal([new CardSortKey(CardSearchField.Due, Descending: false)], search.Sort);
    }

    [Fact]
    public void No_filters_match_everything_most_recently_updated_first()
    {
        var search = Configuration().CreateMapper().Map<CardSearch>(new CardQuery { ProjectIds = [1] });

        Assert.Null(search.Where);
        Assert.Equal([new CardSortKey(CardSearchField.Updated, Descending: true)], search.Sort);
    }

    /// <summary>
    /// Run through the card service as GET cards/query is. The tag is matched by its exact
    /// spelling, as it always was here: POST cards/search is the one that ignores case.
    /// </summary>
    [Theory]
    [InlineData("login", null, null, null, "AGP-2")]
    [InlineData("AGP-3", null, null, null, "AGP-3")]
    [InlineData(null, 1L, null, null, "AGP-2,APOL-1")]
    [InlineData(null, null, "IN PROGRESS", null, "AGP-2")]
    [InlineData(null, null, null, "Regression", "AGP-4")]
    [InlineData(null, null, null, "regression", "AGP-2")]
    public async Task Each_filter_finds_what_it_always_did(string? term, long? type, string? state, string? tag, string expected)
    {
        var page = await CardServiceHarness.Build(_db).QueryAsync(new CardQuery
        {
            ProjectIds = CardSearchWorld.Readable,
            Term = term,
            TypeId = type,
            State = state,
            Tag = tag,
            Sort = "ref",
            Descending = false,
        });

        Assert.Equal(expected, string.Join(",", page.Items.Select(c => $"{c.ProjectKey}-{c.Number}")));
    }
}
