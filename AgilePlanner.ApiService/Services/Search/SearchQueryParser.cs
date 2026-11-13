using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories.Search;
using AgilePlanner.Dtos.Search;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AgilePlanner.ApiService.Services.Search;

/// <summary>
/// Reads the search syntax into a filter (Specs/AdvancedSearch.md D2).
/// </summary>
/// <remarks>
/// <para>
/// The grammar, in full:
/// </para>
/// <code>
/// query    := sequence (OR sequence)*
/// sequence := item (SPACE item)*
/// item     := "(" sequence (OR sequence)+ ")" | term
/// term     := "-"? (key ":" values | phrase | word)
/// </code>
/// <para>
/// <c>OR</c> is uppercase and binds loosest, so <c>a b OR c d</c> is "a and b, or c and d".
/// Grouping goes one level deep and no further, which is what lets every search show as chips.
/// </para>
/// <para>
/// Anything that does not read is refused with the span it is about, never skipped: running the
/// part that did read would show a broader result that looks like the right one. Values are left
/// as typed; whether "jdoe" is a person or "-7d" a date is the resolver's question, because only it
/// can look things up.
/// </para>
/// </remarks>
public sealed partial class SearchQueryParser
{
    public const int MaxQueryLength = 2000;
    public const int MaxValueLength = 200;
    public const int MaxValuesPerClause = 100;
    public const int MaxConditions = 30;

    private enum TokenKind { Open, Close, Or, Term }

    private readonly record struct Token(TokenKind Kind, string Text, int At)
    {
        public TextSpan Span => new(At, Text.Length);
    }

    private readonly List<Token> _tokens;
    private readonly SearchFieldSet _fields;
    private readonly SearchFilterDto _filter = new();
    private readonly Dictionary<SearchNodeDto, TextSpan> _spans = new(ReferenceEqualityComparer.Instance);
    private int _next;
    private int _conditions;

    private SearchQueryParser(List<Token> tokens, SearchFieldSet fields)
    {
        _tokens = tokens;
        _fields = fields;
    }

    /// <summary>
    /// Reads a search. Null or blank text is the empty search, which matches everything in scope.
    /// </summary>
    /// <param name="query">The search as typed.</param>
    /// <param name="fields">The fields it can name. The core fields when omitted.</param>
    /// <exception cref="ApiErrorException">When the text does not read, with the span at fault.</exception>
    public static ParsedSearch Parse(string? query, SearchFieldSet? fields = null)
    {
        var text = query ?? string.Empty;
        if (text.Length > MaxQueryLength)
        {
            throw new ApiErrorException(SearchErrors.QueryTooLong(MaxQueryLength));
        }
        return new SearchQueryParser(Tokenize(text), fields ?? SearchFieldSet.Core).Run(text.Length);
    }

    private ParsedSearch Run(int length)
    {
        var sequences = new List<List<SearchNodeDto>> { ParseSequence(inGroup: false) };
        while (Peek(TokenKind.Or))
        {
            var or = Take();
            if (sequences[^1].Count == 0)
            {
                throw new ApiErrorException(SearchErrors.MisplacedOr(or.At));
            }
            sequences.Add(ParseSequence(inGroup: false));
            if (sequences[^1].Count == 0)
            {
                throw new ApiErrorException(SearchErrors.MisplacedOr(or.At));
            }
        }
        if (_next < _tokens.Count)
        {
            // ParseSequence stops only at OR, a closing parenthesis, or the end.
            throw new ApiErrorException(SearchErrors.UnexpectedParenthesis(Take().At));
        }

        if (sequences.Count == 1)
        {
            _filter.All = sequences[0];
        }
        else
        {
            // A top-level OR is already the one level of grouping, so a parenthesised group on
            // either side of it would be a second.
            var nested = sequences.SelectMany(s => s).FirstOrDefault(n => n.Any is not null);
            if (nested is not null)
            {
                var span = _spans[nested];
                throw new ApiErrorException(SearchErrors.TooDeep(span.At, span.Length));
            }
            var group = new SearchNodeDto
            {
                Any = sequences.Select(s => new SearchAlternativeDto { All = s }).ToList(),
            };
            _spans[group] = new TextSpan(0, length);
            _filter.All = [group];
        }

        if (_conditions > MaxConditions)
        {
            throw new ApiErrorException(SearchErrors.TooManyConditions(MaxConditions));
        }
        return new ParsedSearch { Filter = _filter, Spans = _spans };
    }

    private List<SearchNodeDto> ParseSequence(bool inGroup)
    {
        var items = new List<SearchNodeDto>();
        while (_next < _tokens.Count && !Peek(TokenKind.Or) && !Peek(TokenKind.Close))
        {
            var token = Take();
            if (token.Kind == TokenKind.Open)
            {
                if (inGroup)
                {
                    throw new ApiErrorException(SearchErrors.TooDeep(token.At, 1));
                }
                items.AddRange(ParseGroup(token));
            }
            else if (ParseTerm(token, inGroup) is { } node)
            {
                items.Add(node);
            }
        }
        return items;
    }

    /// <summary>
    /// A parenthesised group. Without an OR inside, the parentheses only group visually, so their
    /// contents join the surrounding sequence.
    /// </summary>
    private List<SearchNodeDto> ParseGroup(Token open)
    {
        var alternatives = new List<List<SearchNodeDto>> { ParseSequence(inGroup: true) };
        while (Peek(TokenKind.Or))
        {
            var or = Take();
            if (alternatives[^1].Count == 0)
            {
                throw new ApiErrorException(SearchErrors.MisplacedOr(or.At));
            }
            alternatives.Add(ParseSequence(inGroup: true));
            if (alternatives[^1].Count == 0)
            {
                throw new ApiErrorException(SearchErrors.MisplacedOr(or.At));
            }
        }
        if (!Peek(TokenKind.Close))
        {
            throw new ApiErrorException(SearchErrors.UnclosedParenthesis(open.At));
        }
        var close = Take();
        var span = new TextSpan(open.At, close.At - open.At + 1);

        if (alternatives.Count == 1)
        {
            if (alternatives[0].Count == 0)
            {
                throw new ApiErrorException(SearchErrors.EmptyGroup(span.At, span.Length));
            }
            return alternatives[0];
        }
        var group = new SearchNodeDto
        {
            Any = alternatives.Select(a => new SearchAlternativeDto { All = a }).ToList(),
        };
        _spans[group] = span;
        return [group];
    }

    /// <summary>
    /// One term: a qualifier, a phrase, or a word. Returns null for <c>sort:</c>, which belongs to
    /// the whole search rather than to any one place in it.
    /// </summary>
    private SearchNodeDto? ParseTerm(Token token, bool inGroup)
    {
        var negate = token.Text.Length > 1 && token.Text[0] == '-';
        var body = negate ? token.Text[1..] : token.Text;
        var colon = IndexOutsideQuotes(body, ":");
        if (colon > 0 && Key().IsMatch(body[..colon]))
        {
            return ParseQualifier(body[..colon], body[(colon + 1)..], negate, token, inGroup);
        }

        var word = Unquote(body);
        if (word.Length == 0)
        {
            throw new ApiErrorException(SearchErrors.EmptyValue(SearchFields.TextKey, token.At, token.Text.Length));
        }
        return Clause(SearchFields.TextKey, SearchOperator.Contains, [word], negate, token.Span);
    }

    private SearchNodeDto? ParseQualifier(string key, string value, bool negate, Token token, bool inGroup)
    {
        var span = token.Span;
        if (key.Equals("sort", StringComparison.OrdinalIgnoreCase))
        {
            ParseSort(value, negate, span, inGroup);
            return null;
        }
        if (key.Equals("has", StringComparison.OrdinalIgnoreCase))
        {
            if (value.Length == 0)
            {
                throw new ApiErrorException(SearchErrors.EmptyValue("has", span.At, span.Length));
            }
            var names = SplitList(value);
            if (names.Count > 1)
            {
                throw new ApiErrorException(SearchErrors.ListNotAllowed("has", span.At, span.Length));
            }
            var target = FindField(Unquote(names[0]), span);
            if (!target.CanBeEmpty)
            {
                throw new ApiErrorException(SearchErrors.OperatorNotAllowed(
                    target.Key, SearchOperatorNames.Display(SearchOperator.Has), span.At, span.Length));
            }
            return Clause(target.Key, SearchOperator.Has, [], negate, span);
        }

        var field = FindField(key, span);
        if (value.Length == 0)
        {
            throw new ApiErrorException(SearchErrors.EmptyValue(field.Key, span.At, span.Length));
        }

        // Text is matched literally, so "title:>5" looks for ">5" rather than comparing.
        if (field.Kind != SearchFieldKind.Text)
        {
            if (Comparison(value) is { } comparison)
            {
                var (op, rest) = comparison;
                var operands = SplitList(rest);
                if (operands.Count != 1)
                {
                    throw new ApiErrorException(SearchErrors.ListNotAllowed(field.Key, span.At, span.Length));
                }
                return Clause(field.Key, Allowed(field, op, span), [NonEmpty(Unquote(operands[0]), field, span)], negate, span);
            }

            var range = IndexOutsideQuotes(value, "..");
            if (range >= 0)
            {
                var from = value[..range];
                var until = value[(range + 2)..];
                if (SplitList(from).Count > 1 || SplitList(until).Count > 1)
                {
                    throw new ApiErrorException(SearchErrors.ListNotAllowed(field.Key, span.At, span.Length));
                }
                if (Unquote(from).Length == 0 || Unquote(until).Length == 0)
                {
                    throw new ApiErrorException(SearchErrors.InvalidValue(field.Key, value, span.At, span.Length));
                }
                return Clause(
                    field.Key, Allowed(field, SearchOperator.Between, span), [Unquote(from), Unquote(until)], negate, span);
            }
        }

        var values = SplitList(value).Select(v => NonEmpty(Unquote(v), field, span)).ToList();
        return Clause(field.Key, Allowed(field, SearchFields.DefaultOperator(field), span), values, negate, span);
    }

    private void ParseSort(string value, bool negate, TextSpan span, bool inGroup)
    {
        if (inGroup)
        {
            throw new ApiErrorException(SearchErrors.SortInGroup(span.At, span.Length));
        }
        if (negate)
        {
            throw new ApiErrorException(SearchErrors.InvalidValue("sort", "-sort:" + value, span.At, span.Length));
        }
        if (value.Length == 0)
        {
            throw new ApiErrorException(SearchErrors.EmptyValue("sort", span.At, span.Length));
        }
        foreach (var part in SplitList(value).Select(Unquote))
        {
            var descending = part.StartsWith('-');
            var field = FindField(descending ? part[1..] : part, span);
            if (!field.Sortable)
            {
                throw new ApiErrorException(SearchErrors.NotSortable(field.Key, span.At, span.Length));
            }
            _filter.Sort.Add(new SearchSortDto { Field = field.Key, Desc = descending });
        }
    }

    private SearchNodeDto Clause(string key, SearchOperator op, List<string> values, bool negate, TextSpan span)
    {
        if (values.Count > MaxValuesPerClause)
        {
            throw new ApiErrorException(SearchErrors.TooManyValues(key, MaxValuesPerClause, span.At, span.Length));
        }
        if (values.Any(v => v.Length > MaxValueLength))
        {
            throw new ApiErrorException(SearchErrors.ValueTooLong(MaxValueLength, span.At, span.Length));
        }
        _conditions++;
        var node = new SearchNodeDto
        {
            Field = key,
            Op = SearchOperatorNames.NameOf(op),
            Values = values,
            Negate = negate,
        };
        _spans[node] = span;
        return node;
    }

    private SearchFieldDefinition FindField(string key, TextSpan span)
    {
        if (_fields.Find(key) is { } field)
        {
            return field;
        }
        throw new ApiErrorException(_fields.Suggest(key) is { } suggestion
            ? SearchErrors.UnknownFieldSuggestion(key, suggestion, span.At, span.Length)
            : SearchErrors.UnknownField(key, span.At, span.Length));
    }

    private static SearchOperator Allowed(SearchFieldDefinition field, SearchOperator op, TextSpan span)
    {
        if (!SearchFields.OperatorsFor(field).Contains(op))
        {
            throw new ApiErrorException(SearchErrors.OperatorNotAllowed(
                field.Key, SearchOperatorNames.Display(op), span.At, span.Length));
        }
        return op;
    }

    private static string NonEmpty(string value, SearchFieldDefinition field, TextSpan span) =>
        value.Length > 0 ? value : throw new ApiErrorException(SearchErrors.EmptyValue(field.Key, span.At, span.Length));

    private static (SearchOperator Op, string Operand)? Comparison(string value)
    {
        foreach (var (prefix, op) in Comparisons)
        {
            if (value.StartsWith(prefix, StringComparison.Ordinal))
            {
                return (op, value[prefix.Length..]);
            }
        }
        return null;
    }

    // Two-character prefixes first, so ">=" is not read as ">" followed by "=5".
    private static readonly (string Prefix, SearchOperator Op)[] Comparisons =
    [
        (">=", SearchOperator.GreaterOrEqual),
        ("<=", SearchOperator.LessOrEqual),
        (">", SearchOperator.GreaterThan),
        ("<", SearchOperator.LessThan),
    ];

    // ---------------------------------------------------------------- characters

    private static List<Token> Tokenize(string text)
    {
        var tokens = new List<Token>();
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }
            if (c is '(' or ')')
            {
                tokens.Add(new Token(c == '(' ? TokenKind.Open : TokenKind.Close, c.ToString(), i));
                i++;
                continue;
            }

            var start = i;
            var quoteAt = -1;
            while (i < text.Length)
            {
                var ch = text[i];
                if (quoteAt >= 0)
                {
                    if (ch == '\\' && i + 1 < text.Length)
                    {
                        i += 2;
                        continue;
                    }
                    if (ch == '"')
                    {
                        quoteAt = -1;
                    }
                    i++;
                    continue;
                }
                if (char.IsWhiteSpace(ch) || ch is '(' or ')')
                {
                    break;
                }
                if (ch == '"')
                {
                    quoteAt = i;
                }
                i++;
            }
            if (quoteAt >= 0)
            {
                throw new ApiErrorException(SearchErrors.UnclosedQuote(quoteAt, text.Length - quoteAt));
            }
            var raw = text[start..i];
            tokens.Add(new Token(raw == "OR" ? TokenKind.Or : TokenKind.Term, raw, start));
        }
        return tokens;
    }

    /// <summary>
    /// A value with its quotes removed and the escapes inside them applied: <c>"In \"review\""</c>
    /// is <c>In "review"</c>. A backslash outside quotes is an ordinary character.
    /// </summary>
    internal static string Unquote(string value)
    {
        var result = new StringBuilder(value.Length);
        var quoted = false;
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c == '"')
            {
                quoted = !quoted;
            }
            else if (quoted && c == '\\' && i + 1 < value.Length)
            {
                result.Append(value[++i]);
            }
            else
            {
                result.Append(c);
            }
        }
        return result.ToString();
    }

    /// <summary>
    /// A value split at the commas that are not inside quotes, each part still quoted.
    /// </summary>
    private static List<string> SplitList(string value)
    {
        var parts = new List<string>();
        var start = 0;
        var quoted = false;
        for (var i = 0; i < value.Length; i++)
        {
            if (quoted && value[i] == '\\')
            {
                i++;
            }
            else if (value[i] == '"')
            {
                quoted = !quoted;
            }
            else if (!quoted && value[i] == ',')
            {
                parts.Add(value[start..i]);
                start = i + 1;
            }
        }
        parts.Add(value[start..]);
        return parts;
    }

    private static int IndexOutsideQuotes(string value, string needle)
    {
        var quoted = false;
        for (var i = 0; i < value.Length; i++)
        {
            if (quoted && value[i] == '\\')
            {
                i++;
            }
            else if (value[i] == '"')
            {
                quoted = !quoted;
            }
            else if (!quoted && string.CompareOrdinal(value, i, needle, 0, needle.Length) == 0)
            {
                return i;
            }
        }
        return -1;
    }

    private bool Peek(TokenKind kind) => _next < _tokens.Count && _tokens[_next].Kind == kind;

    private Token Take() => _tokens[_next++];

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]*(\\.[A-Za-z][A-Za-z0-9_]*)?$")]
    private static partial Regex Key();
}
