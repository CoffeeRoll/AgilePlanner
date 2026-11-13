using AgilePlanner.DataAccess.PlannerContext.Data;

namespace AgilePlanner.Tests;

/// <summary>
/// The search cases again, against a real PostgreSQL (Specs/AdvancedSearch.md, Testing).
/// </summary>
/// <remarks>
/// <para>
/// The in-memory provider runs the compiled expressions in .NET, where everything can be
/// evaluated. PostgreSQL has to translate them, and some shapes it cannot: a translation failure
/// surfaces only when that query first runs, as a 500 on the search page. These run every case of
/// <see cref="CardSearchTests"/> through the real translation, against a database migrated the way
/// a deployment's is.
/// </para>
/// <para>
/// Gated on AGP_TEST_POSTGRES, a connection string to a server where the role may create
/// databases; each run creates its own and drops it afterwards. Locally that can be any throwaway
/// container (<c>docker run -e POSTGRES_PASSWORD=pw -p 5433:5432 postgres</c>, then
/// <c>Host=localhost;Port=5433;Username=postgres;Password=pw</c>). Skipped rather than passed when it
/// is not set, so a run without a database is visibly not checking this. The database is
/// built once per run by <see cref="CardSearchPostgresFixture"/>.
/// </para>
/// </remarks>
public class CardSearchPostgresTests(CardSearchPostgresFixture fixture) : IClassFixture<CardSearchPostgresFixture>
{
    private ApplicationDbContext Db()
    {
        Assert.SkipWhen(fixture.Db is null, "AGP_TEST_POSTGRES is not set.");
        return fixture.Db!;
    }

    [Theory]
    [MemberData(nameof(CardSearchWorld.Cases), MemberType = typeof(CardSearchWorld))]
    public async Task Each_field_matches_what_it_names(string text, string[] expected) =>
        Assert.Equal(expected.Order(), (await CardSearchWorld.SearchAsync(Db(), text)).Order());

    [Theory]
    [MemberData(nameof(CardSearchWorld.SortCases), MemberType = typeof(CardSearchWorld))]
    public async Task Sorts_by_every_key_in_turn_with_empty_values_last(string text, string[] expected) =>
        Assert.Equal(expected, await CardSearchWorld.SearchAsync(Db(), text));

    [Theory]
    [MemberData(nameof(CardSearchWorld.SortableKeys), MemberType = typeof(CardSearchWorld))]
    public async Task Every_sortable_key_sorts_both_ways_and_keeps_every_card(string key)
    {
        var db = Db();
        var all = (await CardSearchWorld.SearchAsync(db, "")).Order();

        Assert.Equal(all, (await CardSearchWorld.SearchAsync(db, $"sort:{key}")).Order());
        Assert.Equal(all, (await CardSearchWorld.SearchAsync(db, $"sort:-{key}")).Order());
    }

    [Fact]
    public async Task Today_means_today_where_the_searcher_is()
    {
        var db = Db();
        var losAngeles = TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles");

        Assert.Equal(["APOL-1"], await CardSearchWorld.SearchAsync(db, "created:today", losAngeles));
    }
}
