using AgilePlanner.ApiService.Services.Search;
using AgilePlanner.Dtos.Search;

namespace AgilePlanner.Tests;

/// <summary>
/// Writing a filter as text, for filters that were built rather than typed.
/// </summary>
/// <remarks>
/// A builder can produce values no person would type bare: a tag with a comma in it, a phrase that
/// starts with a dash, the word OR. Each must come out quoted so that reading the text back gives
/// the same filter, or the chips and the text would disagree about what is being searched.
/// </remarks>
public class SearchQueryFormatterTests
{
    private static SearchNodeDto Clause(string field, string op, params string[] values) =>
        new() { Field = field, Op = op, Values = [.. values] };

    [Theory]
    [InlineData("tag", "in", "a,b", "tag:\"a,b\"")]
    [InlineData("sprint", "in", "Sprint 14", "sprint:\"Sprint 14\"")]
    [InlineData("title", "contains", "1..2", "title:\"1..2\"")]
    [InlineData("title", "contains", "<b>", "title:\"<b>\"")]
    [InlineData("title", "contains", "C:\\temp", "title:\"C:\\\\temp\"")]
    [InlineData("text", "contains", "-not-negated", "\"-not-negated\"")]
    [InlineData("text", "contains", "OR", "\"OR\"")]
    [InlineData("text", "contains", "key:value", "\"key:value\"")]
    public void Quotes_a_value_the_parser_would_read_as_something_else(string field, string op, string value, string text)
    {
        var filter = new SearchFilterDto { All = [Clause(field, op, value)] };

        Assert.Equal(text, SearchQueryFormatter.Format(filter));
        Assert.Equal([value], Assert.Single(SearchQueryParser.Parse(text).Filter.All).Values);
    }

    [Fact]
    public void Writes_a_group_that_shares_the_search_in_parentheses()
    {
        var filter = new SearchFilterDto
        {
            All =
            [
                Clause("is", "in", "open"),
                new SearchNodeDto
                {
                    Any =
                    [
                        new SearchAlternativeDto { All = [Clause("assignee", "in", "me")] },
                        new SearchAlternativeDto { All = [Clause("creator", "in", "me"), Clause("type", "in", "bug")] },
                    ],
                },
            ],
        };

        Assert.Equal("is:open (assignee:me OR creator:me type:bug)", SearchQueryFormatter.Format(filter));
    }

    [Fact]
    public void Writes_a_lone_group_as_a_top_level_or()
    {
        var filter = new SearchFilterDto
        {
            All =
            [
                new SearchNodeDto
                {
                    Any =
                    [
                        new SearchAlternativeDto { All = [Clause("type", "in", "bug")] },
                        new SearchAlternativeDto { All = [Clause("type", "in", "story")] },
                    ],
                },
            ],
        };

        Assert.Equal("type:bug OR type:story", SearchQueryFormatter.Format(filter));
    }

    [Fact]
    public void Writes_every_operator_the_way_it_is_typed()
    {
        var filter = new SearchFilterDto
        {
            All =
            [
                Clause("points", "gte", "5"),
                Clause("due", "lt", "today"),
                Clause("created", "between", "2026-10-01", "2026-10-31"),
                new SearchNodeDto { Field = "assignee", Op = "has", Negate = true },
                Clause("text", "contains", "a", "b"),
            ],
            Sort = [new SearchSortDto { Field = "due" }, new SearchSortDto { Field = "priority", Desc = true }],
        };

        Assert.Equal(
            "points:>=5 due:<today created:2026-10-01..2026-10-31 -has:assignee text:a,b sort:due,-priority",
            SearchQueryFormatter.Format(filter));
    }
}
