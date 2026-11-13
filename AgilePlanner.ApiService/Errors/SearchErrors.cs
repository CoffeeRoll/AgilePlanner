using AgilePlanner.PluginSdk;

namespace AgilePlanner.ApiService.Errors;

/// <summary>
/// Why a search was refused: text that does not read, a field or value that does not exist, or a
/// search too large to run (Specs/AdvancedSearch.md D2, D5).
/// </summary>
/// <remarks>
/// A refused search returns no results rather than running whatever could be read, because a
/// broader result looks exactly like the right one. Errors about the text carry <c>at</c> and
/// <c>length</c>, the span of the query they are about, so a query bar can underline it. When the
/// search came as a filter rather than text, <c>at</c> is -1.
/// </remarks>
public static class SearchErrors
{
    public static ApiError QueryAndFilter() => new(
        "search.queryAndFilter",
        "Send the search as text or as a filter, not both.");

    public static ApiError QueryTooLong(int max) => new(
        "search.queryTooLong",
        $"A search may be at most {max} characters long.",
        ("count", max));

    public static ApiError UnclosedQuote(int at, int length) => new(
        "search.unclosedQuote",
        "A quote in the search is never closed.",
        ("at", at),
        ("length", length));

    public static ApiError UnclosedParenthesis(int at) => new(
        "search.unclosedParenthesis",
        "A parenthesis in the search is never closed.",
        ("at", at),
        ("length", 1));

    public static ApiError UnexpectedParenthesis(int at) => new(
        "search.unexpectedParenthesis",
        "A parenthesis in the search closes something that was never opened.",
        ("at", at),
        ("length", 1));

    public static ApiError EmptyGroup(int at, int length) => new(
        "search.emptyGroup",
        "Parentheses in the search hold nothing.",
        ("at", at),
        ("length", length));

    public static ApiError MisplacedOr(int at) => new(
        "search.misplacedOr",
        "OR needs something on both sides.",
        ("at", at),
        ("length", 2));

    public static ApiError TooDeep(int at, int length) => new(
        "search.tooDeep",
        "Groups can't be nested. Use one level of parentheses.",
        ("at", at),
        ("length", length));

    public static ApiError SortInGroup(int at, int length) => new(
        "search.sortInGroup",
        "sort: applies to the whole search, so it can't go inside parentheses.",
        ("at", at),
        ("length", length));

    public static ApiError EmptyValue(string field, int at, int length) => new(
        "search.emptyValue",
        $"{field} needs a value after the colon.",
        ("field", field),
        ("at", at),
        ("length", length));

    public static ApiError UnknownField(string field, int at, int length) => new(
        "search.unknownField",
        $"There is no field called \"{field}\".",
        ("field", field),
        ("at", at),
        ("length", length));

    public static ApiError UnknownFieldSuggestion(string field, string suggestion, int at, int length) => new(
        "search.unknownFieldSuggestion",
        $"There is no field called \"{field}\". Did you mean \"{suggestion}\"?",
        ("field", field),
        ("suggestion", suggestion),
        ("at", at),
        ("length", length));

    /// <param name="op">The operator as written, such as <c>&gt;=</c> or <c>between</c>.</param>
    public static ApiError OperatorNotAllowed(string field, string op, int at, int length) => new(
        "search.operatorNotAllowed",
        $"{field} can't be compared with {op}.",
        ("field", field),
        ("op", op),
        ("at", at),
        ("length", length));

    public static ApiError ListNotAllowed(string field, int at, int length) => new(
        "search.listNotAllowed",
        $"{field} is compared with one value here, not a list.",
        ("field", field),
        ("at", at),
        ("length", length));

    /// <summary>
    /// A filter clause sent as data that is missing its field or operator, or has the wrong number
    /// of values for its operator. Text that parses never produces one.
    /// </summary>
    public static ApiError IncompleteClause(string field) => new(
        "search.incompleteClause",
        $"The condition on {field} is not complete.",
        ("field", field));

    public static ApiError InvalidValue(string field, string value, int at, int length) => new(
        "search.invalidValue",
        $"\"{value}\" isn't a valid value for {field}.",
        ("field", field),
        ("value", value),
        ("at", at),
        ("length", length));

    public static ApiError UnknownValue(string field, string value, int at, int length) => new(
        "search.unknownValue",
        $"Nothing called \"{value}\" matches {field} in the projects you can see.",
        ("field", field),
        ("value", value),
        ("at", at),
        ("length", length));

    public static ApiError TooManyConditions(int max) => new(
        "search.tooManyConditions",
        $"A search may have at most {max} conditions.",
        ("count", max));

    public static ApiError TooManyValues(string field, int max, int at, int length) => new(
        "search.tooManyValues",
        $"{field} may list at most {max} values.",
        ("field", field),
        ("count", max),
        ("at", at),
        ("length", length));

    public static ApiError ValueTooLong(int max, int at, int length) => new(
        "search.valueTooLong",
        $"A value in a search may be at most {max} characters long.",
        ("count", max),
        ("at", at),
        ("length", length));

    public static ApiError NotSortable(string field, int at, int length) => new(
        "search.notSortable",
        $"Results can't be sorted by {field}.",
        ("field", field),
        ("at", at),
        ("length", length));

    public static ApiError UnknownTimeZone(string zone) => new(
        "search.unknownTimeZone",
        $"\"{zone}\" isn't a time zone this server knows.",
        ("zone", zone));

    public static ApiError TooSlow() => new(
        "search.tooSlow",
        "This search took too long. Narrow it and try again.");
}
