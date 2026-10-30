using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Services.Search;
using AgilePlanner.Dtos.Search;

namespace AgilePlanner.Tests;

/// <summary>
/// The search syntax (Specs/AdvancedSearch.md D2): what each form reads as, and what is refused.
/// </summary>
/// <remarks>
/// Most cases are written as text in and canonical text out, because the canonical form is what a
/// query bar shows back and what a saved search stores. Each one is also read a second time, which
/// pins the promise the builder rests on: canonical text reads back into the same filter.
/// </remarks>
public class SearchQueryParserTests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("type:bug", "type:bug")]
    [InlineData("Type:Bug", "type:Bug")]
    [InlineData("programepic:AGP-1", "programEpic:AGP-1")]
    [InlineData("state:new,\"In review\"", "state:new,\"In review\"")]
    [InlineData("-tag:wontfix", "-tag:wontfix")]
    [InlineData("points:>=5", "points:>=5")]
    [InlineData("due:<today", "due:<today")]
    [InlineData("created:>=-7d", "created:>=-7d")]
    [InlineData("created:2026-10-01..2026-10-31", "created:2026-10-01..2026-10-31")]
    [InlineData("has:due -has:assignee", "has:due -has:assignee")]
    [InlineData("assignee:none", "assignee:none")]
    [InlineData("is:blocked,flagged", "is:blocked,flagged")]
    [InlineData("sort:-priority,due", "sort:-priority,due")]
    [InlineData("sort:due type:bug", "type:bug sort:due")]
    [InlineData("\"checkout timeout\"", "\"checkout timeout\"")]
    [InlineData("login fails", "login fails")]
    [InlineData("AGP-42", "AGP-42")]
    [InlineData("-\"two words\"", "-\"two words\"")]
    [InlineData("\"say \\\"hi\\\"\"", "\"say \\\"hi\\\"\"")]
    [InlineData("is:open (assignee:me OR creator:me)", "is:open (assignee:me OR creator:me)")]
    [InlineData("type:bug priority:high OR type:story points:>8", "type:bug priority:high OR type:story points:>8")]
    [InlineData("(type:bug)", "type:bug")]
    [InlineData("  type:bug   is:open  ", "type:bug is:open")]
    public void Reads_into_the_canonical_form_and_back(string text, string canonical)
    {
        var filter = SearchQueryParser.Parse(text).Filter;

        Assert.Equal(canonical, SearchQueryFormatter.Format(filter));
        Assert.Equal(canonical, SearchQueryFormatter.Format(SearchQueryParser.Parse(canonical).Filter));
    }

    /// <summary>
    /// Text is matched literally, so a text field never compares: "title:>5" looks for "&gt;5".
    /// </summary>
    [Fact]
    public void A_text_field_takes_its_value_literally()
    {
        var clause = Assert.Single(SearchQueryParser.Parse("title:>5").Filter.All);

        Assert.Equal("contains", clause.Op);
        Assert.Equal([">5"], clause.Values);
        Assert.Equal("title:\">5\"", SearchQueryFormatter.Format(SearchQueryParser.Parse("title:>5").Filter));
    }

    [Fact]
    public void A_clause_carries_its_field_operator_values_and_negation()
    {
        var clause = Assert.Single(SearchQueryParser.Parse("-state:new,\"In review\"").Filter.All);

        Assert.Equal("state", clause.Field);
        Assert.Equal("in", clause.Op);
        Assert.Equal(["new", "In review"], clause.Values);
        Assert.True(clause.Negate);
    }

    [Fact]
    public void Bare_words_are_text_clauses_and_must_all_match()
    {
        var all = SearchQueryParser.Parse("login fails").Filter.All;

        Assert.Equal(2, all.Count);
        Assert.All(all, n => Assert.Equal((SearchFields.TextKey, "contains"), (n.Field, n.Op)));
        Assert.Equal(["login", "fails"], all.Select(n => n.Values.Single()));
    }

    [Fact]
    public void A_parenthesised_or_is_a_group_beside_the_other_conditions()
    {
        var all = SearchQueryParser.Parse("is:open (assignee:me OR creator:me)").Filter.All;

        Assert.Equal(2, all.Count);
        Assert.Equal("is", all[0].Field);
        var group = all[1].Any!;
        Assert.Equal(["assignee", "creator"], group.Select(a => a.All.Single().Field));
    }

    /// <summary>
    /// OR binds loosest: "a b OR c d" is "(a and b) or (c and d)", one group holding everything.
    /// </summary>
    [Fact]
    public void A_top_level_or_makes_the_whole_search_one_group()
    {
        var all = SearchQueryParser.Parse("type:bug priority:high OR type:story").Filter.All;

        var group = Assert.Single(all).Any!;
        Assert.Equal(2, group.Count);
        Assert.Equal(["type", "priority"], group[0].All.Select(n => n.Field));
        Assert.Equal(["type"], group[1].All.Select(n => n.Field));
    }

    /// <summary>
    /// Lowercase "or" is a word, so a phrase or a search for the word itself still works.
    /// </summary>
    [Fact]
    public void Only_uppercase_or_is_the_operator()
    {
        var all = SearchQueryParser.Parse("this or that").Filter.All;

        Assert.Equal(3, all.Count);
        Assert.All(all, n => Assert.Null(n.Any));
    }

    [Fact]
    public void Sort_belongs_to_the_whole_search()
    {
        var filter = SearchQueryParser.Parse("type:bug sort:-priority,due").Filter;

        Assert.Single(filter.All);
        Assert.Equal([("priority", true), ("due", false)], filter.Sort.Select(s => (s.Field, s.Desc)));
    }

    [Fact]
    public void Each_clause_knows_where_it_was_written()
    {
        var parsed = SearchQueryParser.Parse("type:bug assignee:jdoe");

        Assert.Equal(new TextSpan(9, 13), parsed.Spans[parsed.Filter.All[1]]);
    }

    // ---------------------------------------------------------------- refused

    [Theory]
    [InlineData("\"open", "search.unclosedQuote", 0)]
    [InlineData("type:bug \"half", "search.unclosedQuote", 9)]
    [InlineData("(type:bug OR type:story", "search.unclosedParenthesis", 0)]
    [InlineData("type:bug)", "search.unexpectedParenthesis", 8)]
    [InlineData("()", "search.emptyGroup", 0)]
    [InlineData("OR type:bug", "search.misplacedOr", 0)]
    [InlineData("type:bug OR", "search.misplacedOr", 9)]
    [InlineData("(type:bug OR)", "search.misplacedOr", 10)]
    [InlineData("((type:bug OR is:open) OR is:closed)", "search.tooDeep", 1)]
    [InlineData("(type:bug OR is:open) OR is:closed", "search.tooDeep", 0)]
    [InlineData("(sort:due OR type:bug)", "search.sortInGroup", 1)]
    [InlineData("-sort:due", "search.invalidValue", 0)]
    [InlineData("type:", "search.emptyValue", 0)]
    [InlineData("state:new,", "search.emptyValue", 0)]
    [InlineData("\"\"", "search.emptyValue", 0)]
    [InlineData("asignee:me", "search.unknownFieldSuggestion", 0)]
    [InlineData("is:open zzz:1", "search.unknownField", 8)]
    [InlineData("sort:nonsense", "search.unknownField", 0)]
    [InlineData("type:>bug", "search.operatorNotAllowed", 0)]
    [InlineData("state:a..b", "search.operatorNotAllowed", 0)]
    [InlineData("has:title", "search.operatorNotAllowed", 0)]
    [InlineData("points:>1,2", "search.listNotAllowed", 0)]
    [InlineData("points:1,2..3", "search.listNotAllowed", 0)]
    [InlineData("has:due,start", "search.listNotAllowed", 0)]
    [InlineData("points:..5", "search.invalidValue", 0)]
    [InlineData("sort:description", "search.notSortable", 0)]
    public void Refuses_what_does_not_read_and_says_where(string text, string code, int at)
    {
        var error = Assert.Throws<ApiErrorException>(() => SearchQueryParser.Parse(text)).Error;

        Assert.Equal(code, error.Code);
        Assert.Equal(at, error.Args["at"]);
    }

    [Fact]
    public void A_misspelt_field_suggests_the_one_meant()
    {
        var error = Assert.Throws<ApiErrorException>(() => SearchQueryParser.Parse("asignee:me")).Error;

        Assert.Equal("assignee", error.Args["suggestion"]);
    }

    [Fact]
    public void Limits_the_size_of_a_search()
    {
        var tooManyClauses = string.Join(" ", Enumerable.Range(0, SearchQueryParser.MaxConditions + 1).Select(i => $"w{i}"));
        Assert.Equal("search.tooManyConditions",
            Assert.Throws<ApiErrorException>(() => SearchQueryParser.Parse(tooManyClauses)).Error.Code);

        var longValue = "title:" + new string('x', SearchQueryParser.MaxValueLength + 1);
        Assert.Equal("search.valueTooLong",
            Assert.Throws<ApiErrorException>(() => SearchQueryParser.Parse(longValue)).Error.Code);

        var tooManyValues = "tag:" + string.Join(",", Enumerable.Range(0, SearchQueryParser.MaxValuesPerClause + 1));
        Assert.Equal("search.tooManyValues",
            Assert.Throws<ApiErrorException>(() => SearchQueryParser.Parse(tooManyValues)).Error.Code);

        var longQuery = new string('x', SearchQueryParser.MaxQueryLength + 1);
        Assert.Equal("search.queryTooLong",
            Assert.Throws<ApiErrorException>(() => SearchQueryParser.Parse(longQuery)).Error.Code);
    }
}
