using AgilePlanner.ApiService.Profiles;
using AgilePlanner.ApiService.Repositories.Search;
using AgilePlanner.ApiService.Services.Search;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Search;
using AutoMapper;
using System.Reflection;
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
        CardSearchWorld.Service(_db).SearchAsync(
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

        Assert.DoesNotContain(labels, l => !listed.Contains(l));

        static IEnumerable<string> Paths(JsonNode node, string prefix) => node is JsonObject obj
            ? obj.SelectMany(p => Paths(p.Value!, $"{prefix}.{p.Key}"))
            : [prefix];
    }

    // ------------------------------------------------------------------ nothing forgotten

    /// <summary>
    /// Every property a card stores that no search can name, and why. A stored property that is
    /// neither here nor read by a search field fails the test below, so a new one is decided on
    /// rather than forgotten.
    /// </summary>
    private static readonly Dictionary<string, string> NotSearchable = new()
    {
        ["BoardId"] = "Which board shows the card, which the board itself answers; its state is what a search asks.",
        ["ColumnId"] = "Its column on that board, which follows from its state.",
        ["SwimlaneId"] = "Its lane on that board, a way of drawing it.",
        ["SortOrder"] = "Its place in a list someone ordered by hand, which means nothing outside that list.",
        ["Version"] = "Different after every write and nothing more. It is how an editor tells that its copy is old.",
        ["Color"] = "How the card is drawn, which says nothing about the work.",
        ["CreatedByUserId"] = "Never set; creator: matches the username a card records instead (CreatedByName).",
        ["IsDeleted"] = "Every search leaves deleted cards out (D5); the archive lists them.",
    };

    [Fact]
    public async Task Every_property_a_card_stores_is_searchable_or_says_why_not()
    {
        var stored = _db.Model.FindEntityType(typeof(Card))!.GetProperties().Select(p => p.Name).ToHashSet();
        var read = (await Reachable()).SelectMany(f => f.Reads).ToHashSet();

        var forgotten = stored.Except(read).Except(NotSearchable.Keys).Order().ToList();
        Assert.True(forgotten.Count == 0,
            "No search field reads these card properties: " + string.Join(", ", forgotten) + ". Give each a " +
            "field in CardSearchField and a key in SearchFields, or list it in NotSearchable with the reason.");

        var stale = NotSearchable.Keys.Where(k => read.Contains(k) || !stored.Contains(k)).ToList();
        Assert.True(stale.Count == 0,
            "These are listed as not searchable but are searchable now, or no longer stored: " + string.Join(", ", stale));
    }

    /// <summary>
    /// The other half: a field written in <see cref="CardSearchField"/> that no key or shorthand
    /// reaches is one nobody can search by, however its property is covered.
    /// </summary>
    [Fact]
    public async Task Every_card_field_is_reached_by_a_key_or_a_shorthand()
    {
        var declared = typeof(CardSearchField).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(CardSearchField))
            .Select(p => (CardSearchField)p.GetValue(null)!);
        var reachable = await Reachable();

        var unreached = declared.Where(f => !reachable.Contains(f)).Select(f => f.Name).ToList();
        Assert.True(unreached.Count == 0, "No key or is: shorthand searches these fields: " + string.Join(", ", unreached));
    }

    /// <summary>
    /// Every field a search can reach: each key's, the plugin fields', and those only the
    /// <c>is:</c> shorthands test, read from what they resolve to.
    /// </summary>
    private async Task<HashSet<CardSearchField>> Reachable()
    {
        var scope = CardSearchWorld.Scope();
        var shorthands = await CardSearchWorld.Resolver(_db).ResolveAsync(
            new SearchFilterDto { All = [new SearchNodeDto { Field = SearchFields.IsKey, Op = "in", Values = [.. SearchFields.IsValues] }] },
            spans: null,
            scope);

        return [.. scope.Fields.All.Select(f => f.Field).OfType<CardSearchField>(), .. Fields(shorthands.Where!)];

        static IEnumerable<CardSearchField> Fields(CardCondition condition) => condition switch
        {
            AllCondition all => all.Conditions.SelectMany(Fields),
            AnyCondition any => any.Conditions.SelectMany(Fields),
            NotCondition not => Fields(not.Condition),
            FieldCondition field => [field.Field],
            _ => [],
        };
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
