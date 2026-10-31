using AgilePlanner.ApiService.Profiles;
using AgilePlanner.ApiService.Services.Search;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.Dtos.Search;
using AutoMapper;
using System.Text.Json.Nodes;

namespace AgilePlanner.Tests;

/// <summary>
/// The field registry as GET search/fields serves it (Specs/AdvancedSearch.md D4), and the promises
/// a builder rests on: everything it offers is something the search accepts, and has a label.
/// </summary>
/// <remarks>
/// A builder offers exactly what this list says, so a listed operator the compiler cannot run, or a
/// keyword the resolver refuses, is a chip that fails the moment someone picks it. These run every
/// one of them, which is what keeps the list and the search from drifting apart.
/// </remarks>
public class SearchFieldRegistryTests : IDisposable
{
    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public SearchFieldRegistryTests()
    {
        CardSearchWorld.Seed(_db);
    }

    public void Dispose() => _db.Dispose();

    private static List<SearchFieldDto> Served() => TestMapper.Instance.Map<List<SearchFieldDto>>(SearchFields.All);

    private Task<CardSearchResultDto> Run(string field, string op, List<string> values) =>
        new CardSearchService(CardSearchWorld.Resolver(_db), CardServiceHarness.Build(_db)).SearchAsync(
            new CardSearchRequestDto
            {
                Filter = new SearchFilterDto { All = [new SearchNodeDto { Field = field, Op = op, Values = values }] },
            },
            CardSearchWorld.Alice,
            CardSearchWorld.Readable);

    [Fact]
    public void TheConfigurationIsValid() =>
        new MapperConfiguration(c => c.AddProfile<SearchFieldProfile>()).AssertConfigurationIsValid();

    [Fact]
    public void Each_field_says_what_a_builder_needs_to_offer_it()
    {
        var fields = Served().ToDictionary(f => f.Key);

        Assert.Equal(SearchFields.All.Select(f => f.Key), fields.Keys);

        var assignee = fields["assignee"];
        Assert.Equal("user", assignee.Kind);
        Assert.Equal(["in", "has"], assignee.Operators);
        Assert.Equal(["me", "none"], assignee.Keywords);
        Assert.True(assignee.Sortable);
        Assert.True(assignee.Suggested);

        Assert.Equal("calendarDate", fields["due"].Kind);
        Assert.Equal(["in", "gt", "gte", "lt", "lte", "between", "has"], fields["due"].Operators);
        Assert.Equal(["today", "none"], fields["due"].Keywords);
        Assert.Equal(["today"], fields["created"].Keywords);
        Assert.Equal(["current", "none"], fields["sprint"].Keywords);

        Assert.Equal(["contains"], fields["title"].Operators);
        Assert.Empty(fields["title"].Keywords);
        Assert.False(fields["title"].Suggested);

        Assert.Equal(["open", "closed", "blocked", "flagged", "overdue", "unestimated"], fields["is"].Values);
        Assert.Equal(["veryLow", "low", "medium", "high", "veryHigh"], fields["priority"].Values);
        Assert.False(fields["priority"].Suggested);
    }

    public static TheoryData<string, string> EveryOperator()
    {
        var data = new TheoryData<string, string>();
        foreach (var field in Served())
        {
            foreach (var op in field.Operators)
            {
                data.Add(field.Key, op);
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(EveryOperator))]
    public async Task Every_operator_a_field_offers_runs(string field, string op)
    {
        var sample = Sample(Served().Single(f => f.Key == field).Kind);
        List<string> values = op switch
        {
            "has" => [],
            "between" => [sample, sample],
            _ => [sample],
        };

        var result = await Run(field, op, values);

        Assert.Equal(op, result.Filter.All.Single().Op);
    }

    public static TheoryData<string, string> EveryKeywordAndValue()
    {
        var data = new TheoryData<string, string>();
        foreach (var field in Served())
        {
            foreach (var value in field.Keywords.Concat(field.Values))
            {
                data.Add(field.Key, value);
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(EveryKeywordAndValue))]
    public async Task Every_keyword_and_value_a_field_offers_is_accepted(string field, string value)
    {
        var result = await Run(field, "in", [value]);

        Assert.Equal([value], result.Filter.All.Single().Values);
    }

    /// <summary>
    /// Keys, operators and keywords are English identifiers that are never shown as they are (D11),
    /// so each needs a sentence in the web client's catalog. Without one the builder would show
    /// <c>search.fields.blockedReason</c> where it meant "Blocked reason".
    /// </summary>
    [Fact]
    public void Every_field_operator_keyword_and_value_has_an_en_US_label()
    {
        var catalog = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "en-US.search.json")))!;
        var missing = new List<string>();
        foreach (var field in Served())
        {
            Need($"fields.{field.Key}");
            foreach (var op in field.Operators)
            {
                Need($"operators.{op}");
            }
            foreach (var keyword in field.Keywords)
            {
                Need($"keywords.{keyword}");
            }
            foreach (var value in field.Values)
            {
                Need($"values.{field.Key}.{value}");
            }
        }

        Assert.True(missing.Count == 0,
            "These have no sentence in the web client's en-US search.json, so the builder would show " +
            "the raw key: " + string.Join(", ", missing.Distinct()));

        void Need(string path)
        {
            JsonNode? node = catalog;
            foreach (var part in path.Split('.'))
            {
                node = node?[part];
            }
            if (node is null)
            {
                missing.Add(path);
            }
        }
    }

    /// <summary>
    /// The other direction. The client looks these labels up by what the server sends, so no source
    /// file names one and the client's own unused-key check skips them; a label for something the
    /// registry no longer lists would otherwise sit there being translated for nothing.
    /// </summary>
    [Fact]
    public void Every_label_names_something_the_registry_lists()
    {
        var catalog = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "en-US.search.json")))!;
        var served = Served();
        var listed = served.Select(f => $"fields.{f.Key}")
            .Concat(served.SelectMany(f => f.Operators.Select(op => $"operators.{op}")))
            .Concat(served.SelectMany(f => f.Keywords.Select(k => $"keywords.{k}")))
            .Concat(served.SelectMany(f => f.Values.Select(v => $"values.{f.Key}.{v}")))
            .ToHashSet();

        var labels = new[] { "fields", "operators", "keywords", "values" }
            .SelectMany(section => Paths(catalog[section]!, section))
            .ToList();

        Assert.Empty(labels.Where(l => !listed.Contains(l)));

        static IEnumerable<string> Paths(JsonNode node, string prefix) => node is JsonObject obj
            ? obj.SelectMany(p => Paths(p.Value!, $"{prefix}.{p.Key}"))
            : [prefix];
    }

    /// <summary>
    /// A value of each kind that names something in <see cref="CardSearchWorld"/>.
    /// </summary>
    private static string Sample(string kind) => kind switch
    {
        "text" => "login",
        "project" => "AGP",
        "cardType" => "Bug",
        "state" => "New",
        "user" => "alice",
        "priority" => "high",
        "number" => "3",
        "hours" => "1.5",
        "sprint" => "Sprint 14",
        "cardRef" => "AGP-1",
        "tag" => "regression",
        "calendarDate" or "instant" => "2026-10-20",
        "is" => "open",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No sample for this kind."),
    };
}
