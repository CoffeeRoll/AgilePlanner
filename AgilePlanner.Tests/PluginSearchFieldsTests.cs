using AgilePlanner.ApiService.Services.Search;
using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.Dtos.Search;
using Microsoft.Extensions.Logging;

namespace AgilePlanner.Tests;

/// <summary>
/// The card fields plugins declare, as a search names them and GET search/fields serves them
/// (Specs/AdvancedSearch.md D4, Plugins).
/// </summary>
/// <remarks>
/// A builder offers what the served list says, so these run every operator, keyword and option a
/// plugin field lists, as <see cref="SearchFieldRegistryTests"/> does for the core fields.
/// </remarks>
public class PluginSearchFieldsTests : IDisposable
{
    private readonly ApplicationDbContext _db = InMemoryDb.NewContext(Guid.NewGuid().ToString());

    public PluginSearchFieldsTests()
    {
        CardSearchWorld.Seed(_db);
    }

    public void Dispose() => _db.Dispose();

    private static List<SearchFieldDto> Served(IReadOnlyCollection<long>? projectIds = null) =>
        TestMapper.Instance.Map<List<SearchFieldDto>>(
            CardSearchWorld.PluginFields().For(projectIds ?? CardSearchWorld.Readable, new CardSearchWorld.TriageOffInApollo()).All)
            .Where(f => f.Plugin is not null)
            .ToList();

    [Fact]
    public void Each_declared_type_is_served_with_what_a_builder_needs()
    {
        var fields = Served().ToDictionary(f => f.Key);

        Assert.Equal(["triage.severity", "triage.outcome", "triage.size", "triage.score", "triage.dueBy", "triage.notes"], fields.Keys);

        var severity = fields["triage.severity"];
        Assert.Equal("select", severity.Kind);
        Assert.Equal(["in", "gt", "gte", "lt", "lte", "between", "has"], severity.Operators);
        Assert.Equal(["Critical", "High", "Medium", "Low"], severity.Values);
        Assert.Equal(["none"], severity.Keywords);
        Assert.True(severity.Sortable);
        Assert.False(severity.Suggested);

        // Not a scale: matched and sorted, never compared.
        var outcome = fields["triage.outcome"];
        Assert.Equal(["in", "has"], outcome.Operators);
        Assert.True(outcome.Sortable);
        Assert.Equal(["in", "gt", "gte", "lt", "lte", "between", "has"], fields["triage.size"].Operators);

        Assert.Equal("number", fields["triage.score"].Kind);
        Assert.Equal("calendarDate", fields["triage.dueBy"].Kind);
        Assert.Equal(["today", "none"], fields["triage.dueBy"].Keywords);

        var notes = fields["triage.notes"];
        Assert.Equal("text", notes.Kind);
        Assert.Equal(["contains", "has"], notes.Operators);
        Assert.False(notes.Sortable);
    }

    [Fact]
    public void A_served_field_says_which_plugin_labels_it_and_where_it_applies()
    {
        var plugin = Served().Single(f => f.Key == "triage.severity").Plugin!;

        Assert.Equal("triage", plugin.Provider);
        Assert.Equal("Triage", plugin.ProviderName);
        Assert.Equal(typeof(CardSearchWorld.TriageFields).Assembly.GetName().Name, plugin.Package);
        Assert.Equal("Severity", plugin.Label);
        Assert.Equal([1L], plugin.ProjectIds);
    }

    [Fact]
    public void A_plugin_turned_off_in_every_project_searched_has_no_fields()
    {
        Assert.Empty(Served([2]));
    }

    [Fact]
    public void A_field_a_search_could_not_name_is_left_out_with_a_warning()
    {
        var warnings = new Warnings();

        var fields = new PluginSearchFields([new CardSearchWorld.TriageFields(), new CardSearchWorld.TriageFields()], warnings);

        Assert.Equal(
            ["triage.severity", "triage.outcome", "triage.size", "triage.score", "triage.dueBy", "triage.notes"],
            fields.All.Select(f => f.Key));
        Assert.Contains(warnings.Messages, m => m.Contains("triage.bad-key") && m.Contains("a letter followed by"));
        Assert.Contains(warnings.Messages, m => m.Contains("triage.severity") && m.Contains("already has that key"));
        // Kept out by the plugin's own choice, which is nothing to warn about.
        Assert.DoesNotContain(warnings.Messages, m => m.Contains("triage.private"));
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
    public async Task Every_operator_a_plugin_field_offers_runs(string field, string op)
    {
        var sample = Sample(Served().Single(f => f.Key == field));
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
    public async Task Every_keyword_and_option_a_plugin_field_offers_is_accepted(string field, string value)
    {
        var result = await Run(field, "in", [value]);

        Assert.Equal([value], result.Filter.All.Single().Values);
    }

    private Task<CardSearchResultDto> Run(string field, string op, List<string> values) =>
        CardSearchWorld.Service(_db).SearchAsync(
            new CardSearchRequestDto
            {
                Filter = new SearchFilterDto { All = [new SearchNodeDto { Field = field, Op = op, Values = values }] },
            },
            CardSearchWorld.Alice,
            CardSearchWorld.Readable);

    private static string Sample(SearchFieldDto field) => field.Kind switch
    {
        "text" => "flaky",
        "number" => "3",
        "calendarDate" => "2026-10-20",
        "select" => field.Values[0],
        _ => throw new ArgumentOutOfRangeException(nameof(field), field.Kind, "No sample for this kind."),
    };

    private sealed class Warnings : ILogger<PluginSearchFields>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Messages.Add(formatter(state, exception));
            }
        }
    }
}
