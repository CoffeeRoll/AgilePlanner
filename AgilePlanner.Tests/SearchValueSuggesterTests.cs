using AgilePlanner.ApiService.Services.Search;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

namespace AgilePlanner.Tests;

/// <summary>
/// What a query bar offers after <c>field:</c> (GET search/values): values written the way a search
/// names them, from what the caller can read and nothing else.
/// </summary>
public class SearchValueSuggesterTests : IDisposable
{
    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public SearchValueSuggesterTests()
    {
        CardSearchWorld.Seed(_db);
    }

    public void Dispose() => _db.Dispose();

    private async Task<(string Value, string? Detail)[]> Suggest(string field, string? search = null) =>
        [.. (await CardSearchWorld.Suggester(_db).SuggestAsync(field, search, CardSearchWorld.Readable))
            .Select(s => (s.Value, s.Detail))];

    [Fact]
    public async Task Projects_are_the_readable_ones_by_key_with_their_names()
    {
        Assert.Equal([("AGP", "Planner"), ("APOL", "Apollo")], await Suggest("project"));
    }

    [Fact]
    public async Task A_search_matches_the_value_or_what_it_names()
    {
        Assert.Equal([("APOL", "Apollo")], await Suggest("project", "apo"));
        Assert.Equal([("AGP", "Planner")], await Suggest("project", "plan"));
    }

    [Fact]
    public async Task Values_that_start_with_the_search_come_first()
    {
        Assert.Equal(["Epic", "Program Epic"], (await Suggest("type", "epic")).Select(s => s.Value));
    }

    [Fact]
    public async Task Tags_and_states_are_the_ones_in_use_each_spelling_once()
    {
        Assert.Equal(["regression", "UX", "wontfix"], (await Suggest("tag")).Select(s => s.Value), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(["Closed", "In progress", "New"], (await Suggest("state")).Select(s => s.Value));
    }

    [Fact]
    public async Task Sprints_put_the_active_one_first_with_the_projects_it_is_in()
    {
        Assert.Equal([("Sprint 14", "AGP"), ("Sprint 13", "AGP")], await Suggest("sprint"));
    }

    [Fact]
    public async Task People_come_from_the_directory_by_username_with_their_names()
    {
        Assert.Equal([("alice", "Alice")], await Suggest("assignee", "ali"));
        // Matched by email, which the suggestion does not show.
        Assert.Equal(["alice", "bob"], (await Suggest("creator", "example.test")).Select(s => s.Value));
    }

    [Fact]
    public async Task Cards_match_by_title_or_ref_once_something_is_typed()
    {
        Assert.Empty(await Suggest("epic"));
        Assert.Equal([("AGP-1", "Checkout rewrite")], await Suggest("epic", "checkout"));
        Assert.Equal(["AGP-1", "APOL-1"], (await Suggest("linked", "1")).Select(s => s.Value));
        Assert.Equal(["AGP-2"], (await Suggest("ref", "AGP-2")).Select(s => s.Value));
    }

    [Fact]
    public async Task Nothing_outside_the_readable_projects_is_suggested()
    {
        Assert.Empty(await Suggest("parent", "secret"));
        Assert.DoesNotContain("SEC", (await Suggest("project")).Select(s => s.Value));
    }

    [Fact]
    public async Task Fields_with_a_fixed_set_or_free_values_suggest_nothing()
    {
        // A fixed set comes with the field list; free text and numbers have nothing to suggest.
        Assert.Empty(await Suggest("priority"));
        Assert.Empty(await Suggest("is"));
        Assert.Empty(await Suggest("title", "login"));
        Assert.Empty(await Suggest("due"));
    }

    [Fact]
    public async Task Returns_at_most_twenty()
    {
        for (var i = 0; i < 25; i++)
        {
            _db.Sprints.Add(new Sprint { Id = 100 + i, ProjectId = 1, Name = $"Iteration {i}", CreatedByName = "admin" });
        }
        await _db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(SearchValueSuggester.Limit, (await Suggest("sprint")).Length);
    }

    /// <summary>
    /// A query bar asks while someone is still typing <c>asignee:</c>. The search itself says the
    /// field is unknown when it runs; here there is simply nothing to offer.
    /// </summary>
    [Fact]
    public async Task A_field_or_value_no_search_could_hold_has_nothing_to_suggest()
    {
        Assert.Empty(await Suggest("asignee", "al"));
        Assert.Empty(await Suggest(""));
        Assert.Empty(await Suggest("project", new string('a', 201)));
    }
}
