using AgilePlanner.ApiService.Controllers;
using AgilePlanner.ApiService.Repositories;
using AgilePlanner.ApiService.Repositories.Search;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace AgilePlanner.Tests;

/// <summary>
/// The card listings that are not the search: a project's cards, a typeahead, and the endpoint
/// that serves them.
/// </summary>
/// <remarks>
/// Every listing starts from the cards that are not archived and shows them in the order they were
/// dragged into, and each of those rules is written once in the repository. The typeahead matches
/// as the search's "text:" field does, through that field: the two used to be written out
/// separately, and the first test here is what keeps them from drifting apart again.
/// </remarks>
public class CardListingTests : IDisposable
{
    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());
    private int _number;

    public CardListingTests()
    {
        _db.Projects.AddRange(
            new Project { Id = 1, Name = "Agile", Key = "AGP", CreatedByName = "admin" },
            new Project { Id = 2, Name = "Apollo", Key = "APO", CreatedByName = "admin" });
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private Card Add(string title, long projectId = 1, CardType type = CardType.Task, long rank = 0, bool archived = false)
    {
        var card = new Card
        {
            ProjectId = projectId,
            Number = ++_number,
            Title = title,
            CardTypeId = (long)type,
            State = "New",
            SortOrder = rank == 0 ? _number * 1000 : rank,
            IsDeleted = archived,
            CreatedByName = "admin",
        };
        _db.Cards.Add(card);
        _db.SaveChanges();
        return card;
    }

    [Theory]
    [InlineData("login")]
    [InlineData("LOGIN")]
    [InlineData("AGP-2")]
    [InlineData("2")]
    [InlineData("nothing like it")]
    public async Task A_typeahead_finds_what_a_search_for_the_same_text_finds(string term)
    {
        Add("Login page");
        Add("Fix the login button");
        Add("Logout");
        Add("Login elsewhere", projectId: 2);
        var repository = new CardRepository(_db);

        var typeahead = await repository.SearchAsync(1, term, typeId: null, limit: 50);
        var (_, search) = await repository.QueryAsync(new CardSearch
        {
            ProjectIds = [1],
            Where = new FieldCondition(CardSearchField.Text, SearchOperator.Contains, [term]),
        });

        Assert.Equal(search.Select(c => c.Id).Order(), typeahead.Select(c => c.Id).Order());
    }

    [Fact]
    public async Task A_typeahead_is_in_the_project_s_order_of_one_type_and_leaves_archived_cards_out()
    {
        var second = Add("Search two", rank: 2000);
        Add("Search bug", type: CardType.Bug, rank: 1500);
        var first = Add("Search one", rank: 1000);
        Add("Search archived", archived: true);

        var found = await new CardRepository(_db).SearchAsync(1, "search", (long)CardType.Task, limit: 50);

        Assert.Equal([first.Id, second.Id], found.Select(c => c.Id));
    }

    [Fact]
    public async Task A_typeahead_across_projects_lists_by_project_then_order_and_stops_at_its_limit()
    {
        var apollo = Add("Shared", projectId: 2, rank: 10);
        var later = Add("Shared", projectId: 1, rank: 900);
        var earlier = Add("Shared", projectId: 1, rank: 100);

        var all = await new CardRepository(_db).SearchAcrossAsync([1, 2], "shared", typeId: null, limit: 50);
        var two = await new CardRepository(_db).SearchAcrossAsync([1, 2], "shared", typeId: null, limit: 2);

        Assert.Equal([earlier.Id, later.Id, apollo.Id], all.Select(c => c.Id));
        Assert.Equal(2, two.Count);
    }

    /// <summary>
    /// Every project has a card 2. A ref with its key finds that project's, in any case; a bare
    /// number still finds the number in every project searched.
    /// </summary>
    [Theory]
    [InlineData("AGP-2", "Agile two")]
    [InlineData("apo-2", "Apollo two")]
    [InlineData("2", "Agile two", "Apollo two")]
    [InlineData("XYZ-2")]
    public async Task A_ref_with_its_key_finds_that_projects_card_only(string term, params string[] expected)
    {
        Add("Agile one");
        Add("Agile two");
        Add("Apollo two", projectId: 2).Number = 2;
        _db.SaveChanges();

        var found = await new CardRepository(_db).SearchAcrossAsync([1, 2], term, typeId: null, limit: 50);

        Assert.Equal(expected.Order(), found.Select(c => c.Title).Order());
    }

    [Fact]
    public async Task Every_listing_leaves_archived_cards_out()
    {
        var kept = Add("Kept");
        var archived = Add("Archived", archived: true);
        var repository = new CardRepository(_db);

        Assert.Equal([kept.Id], (await repository.GetByProjectAsync(1)).Select(c => c.Id));
        Assert.Equal([kept.Id], (await repository.GetByProjectsAsync([1])).Select(c => c.Id));
        Assert.Equal([kept.Id], (await repository.GetByIdsAsync([kept.Id, archived.Id])).Select(c => c.Id));
        Assert.Null(await repository.GetByProjectAndNumberAsync(1, archived.Number));
    }

    // ---- The endpoint ----

    /// <summary>
    /// Which listing a request got used to depend on the order the endpoint checked its
    /// parameters in. One naming a sprint and a board was answered with the sprint's cards, and
    /// nothing said the board had been ignored.
    /// </summary>
    [Theory]
    [InlineData(10L, 20L, null, null, false)]
    [InlineData(null, 20L, 1L, null, false)]
    [InlineData(null, null, null, 1L, true)]
    [InlineData(null, 20L, null, null, true)]
    public async Task A_request_that_names_two_listings_is_refused(
        long? boardId, long? sprintId, long? backlogProjectId, long? projectId, bool assignedToMe)
    {
        var controller = new CardsController(null!, null!, null!, null!, TestMapper.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        var result = await controller.GetAll(
            boardId, sprintId, backlogProjectId, projectId, search: null, type: null, limit: null, assignedToMe);

        var refused = Assert.IsAssignableFrom<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, refused.StatusCode);
        Assert.Equal("cards.oneScope", Assert.IsAssignableFrom<ProblemDetails>(refused.Value).Extensions["code"]);
    }
}
