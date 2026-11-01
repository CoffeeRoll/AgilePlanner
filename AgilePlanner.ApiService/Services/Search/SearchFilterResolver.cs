using AgilePlanner.ApiService.Errors;
using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Repositories.Search;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Search;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace AgilePlanner.ApiService.Services.Search;

/// <summary>
/// Checks a filter and resolves every value in it to what is stored: "me" to the caller's id,
/// "Sprint 14" to sprint ids, "AGP-12" to a card id, "-7d" to a UTC day (Specs/AdvancedSearch.md D4,
/// D5).
/// </summary>
/// <remarks>
/// <para>
/// A filter arrives here either from the parser or straight from a client, so everything the
/// parser guarantees is checked again: known fields, allowed operators, value counts, one level of
/// grouping, and the size limits. A client building filters cannot get past what a person typing
/// would be refused.
/// </para>
/// <para>
/// Every lookup is confined to <see cref="SearchScope.ProjectIds"/>. A project key, sprint name or
/// card ref outside it is "unknown", exactly as if it did not exist, so an error never confirms the
/// existence of something the caller cannot see.
/// </para>
/// </remarks>
public sealed partial class SearchFilterResolver(
    IProjectRepository _projects,
    IUserRepository _users,
    ISprintRepository _sprints,
    ICardTypeDefinitionRepository _cardTypes,
    ICardRepository _cards)
{
    // The nested Session reaches these through properties: a primary constructor's parameters
    // are not members, so they cannot be read through another instance.
    private IProjectRepository Projects => _projects;
    private IUserRepository Users => _users;
    private ISprintRepository Sprints => _sprints;
    private ICardTypeDefinitionRepository CardTypes => _cardTypes;
    private ICardRepository Cards => _cards;

    public async Task<ResolvedSearch> ResolveAsync(
        SearchFilterDto filter, IReadOnlyDictionary<SearchNodeDto, TextSpan>? spans, SearchScope scope)
    {
        var session = new Session(this, spans, scope);
        if (CountClauses(filter.All) > SearchQueryParser.MaxConditions)
        {
            throw new ApiErrorException(SearchErrors.TooManyConditions(SearchQueryParser.MaxConditions));
        }

        var normalized = new SearchFilterDto();
        var conditions = new List<CardCondition>();
        foreach (var node in filter.All)
        {
            var (condition, canonical) = await session.NodeAsync(node, inGroup: false);
            conditions.Add(condition);
            normalized.All.Add(canonical);
        }

        var sort = new List<CardSortKey>();
        foreach (var key in filter.Sort)
        {
            var field = session.FindField(key.Field, TextSpan.None);
            if (!field.Sortable || field.Field is null)
            {
                throw new ApiErrorException(SearchErrors.NotSortable(field.Key, -1, 0));
            }
            sort.Add(new CardSortKey(field.Field.Value, key.Desc) { Plugin = PluginTarget(field) });
            normalized.Sort.Add(new SearchSortDto { Field = field.Key, Desc = key.Desc });
        }

        var where = conditions.Count switch
        {
            0 => null,
            1 => conditions[0],
            _ => new AllCondition(conditions),
        };
        return new ResolvedSearch(where, sort, normalized);
    }

    private static int CountClauses(IEnumerable<SearchNodeDto> nodes) =>
        nodes.Sum(n => n.Any is { } any ? any.Sum(a => CountClauses(a.All)) : 1);

    /// <summary>
    /// One resolution: the scope, the spans to point errors at, and the lookups made so far, so
    /// that the scope's projects, sprints and types are each loaded at most once per search.
    /// </summary>
    private sealed class Session(
        SearchFilterResolver resolver,
        IReadOnlyDictionary<SearchNodeDto, TextSpan>? spans,
        SearchScope scope)
    {
        private Dictionary<string, Project>? _projectsByKey;
        private IReadOnlyList<Sprint>? _sprints;
        private IReadOnlyList<string>? _tags;
        private Dictionary<string, List<long>>? _typeIdsByName;
        private string? _myUsername;

        public async Task<(CardCondition Condition, SearchNodeDto Canonical)> NodeAsync(SearchNodeDto node, bool inGroup)
        {
            var span = SpanOf(node);
            if (node.Any is not { } any)
            {
                return await ClauseAsync(node, span);
            }
            if (node.Field is not null)
            {
                throw new ApiErrorException(SearchErrors.IncompleteClause(node.Field));
            }
            if (inGroup)
            {
                throw new ApiErrorException(SearchErrors.TooDeep(span.At, span.Length));
            }
            if (any.Count == 0 || any.Any(a => a.All.Count == 0))
            {
                throw new ApiErrorException(SearchErrors.EmptyGroup(span.At, span.Length));
            }

            var alternatives = new List<CardCondition>();
            var canonical = new SearchNodeDto { Any = [] };
            foreach (var alternative in any)
            {
                var conditions = new List<CardCondition>();
                var canonicalAlternative = new SearchAlternativeDto();
                foreach (var inner in alternative.All)
                {
                    var (condition, canonicalInner) = await NodeAsync(inner, inGroup: true);
                    conditions.Add(condition);
                    canonicalAlternative.All.Add(canonicalInner);
                }
                alternatives.Add(conditions.Count == 1 ? conditions[0] : new AllCondition(conditions));
                canonical.Any.Add(canonicalAlternative);
            }
            return (new AnyCondition(alternatives), canonical);
        }

        private async Task<(CardCondition, SearchNodeDto)> ClauseAsync(SearchNodeDto node, TextSpan span)
        {
            var field = FindField(node.Field, span);
            var op = node.Op is null ? SearchFields.DefaultOperator(field) : SearchOperatorNames.Parse(node.Op)
                ?? throw new ApiErrorException(SearchErrors.OperatorNotAllowed(field.Key, node.Op, span.At, span.Length));
            if (!SearchFields.OperatorsFor(field).Contains(op))
            {
                throw new ApiErrorException(SearchErrors.OperatorNotAllowed(
                    field.Key, SearchOperatorNames.Display(op), span.At, span.Length));
            }

            var values = (node.Values ?? []).Select(v => (v ?? string.Empty).Trim()).ToList();
            var expected = op switch
            {
                SearchOperator.Has => values.Count == 0,
                SearchOperator.Between => values.Count == 2,
                SearchOperator.In or SearchOperator.Contains => values.Count >= 1,
                _ => values.Count == 1,
            };
            if (!expected)
            {
                throw new ApiErrorException(SearchErrors.IncompleteClause(field.Key));
            }
            if (values.Count > SearchQueryParser.MaxValuesPerClause)
            {
                throw new ApiErrorException(SearchErrors.TooManyValues(
                    field.Key, SearchQueryParser.MaxValuesPerClause, span.At, span.Length));
            }
            if (values.Any(v => v.Length > SearchQueryParser.MaxValueLength))
            {
                throw new ApiErrorException(SearchErrors.ValueTooLong(SearchQueryParser.MaxValueLength, span.At, span.Length));
            }
            if (values.Any(v => v.Length == 0))
            {
                throw new ApiErrorException(SearchErrors.EmptyValue(field.Key, span.At, span.Length));
            }

            var condition = field.Kind == SearchFieldKind.Is
                ? IsCondition(values, span)
                : await FieldConditionAsync(field, op, values, span);
            var canonical = new SearchNodeDto
            {
                Field = field.Key,
                Op = SearchOperatorNames.NameOf(op),
                Values = values,
                Negate = node.Negate,
            };
            return (node.Negate ? new NotCondition(condition) : condition, canonical);
        }

        private async Task<CardCondition> FieldConditionAsync(
            SearchFieldDefinition field, SearchOperator op, List<string> values, TextSpan span)
        {
            if (PluginTarget(field) is { } plugin)
            {
                return PluginCondition(field, plugin, op, values, span);
            }
            var target = field.Field!.Value;
            if (op == SearchOperator.Has)
            {
                return new FieldCondition(target, SearchOperator.Has, []);
            }

            // "none" is the empty value: assignee:none, or assignee:me,none for "mine or nobody's".
            if (op == SearchOperator.In && field.CanBeEmpty && values.Any(IsNone))
            {
                CardCondition empty = new NotCondition(new FieldCondition(target, SearchOperator.Has, []));
                var rest = values.Where(v => !IsNone(v)).ToList();
                return rest.Count == 0
                    ? empty
                    : new AnyCondition([empty, await FieldConditionAsync(field, op, rest, span)]);
            }

            IReadOnlyList<object> resolved = field.Kind switch
            {
                SearchFieldKind.Text or SearchFieldKind.State => [.. values],
                SearchFieldKind.Tag => [.. await TagSpellingsAsync(values)],
                SearchFieldKind.Project => [.. await Each(values, async v => (object)(await ProjectAsync(field, v, span)).Id)],
                SearchFieldKind.CardType => [.. (await TypeIdsAsync(field, values, span)).Cast<object>()],
                SearchFieldKind.User when target == CardSearchField.Creator =>
                    [.. await Each(values, v => UsernameAsync(field, v, span))],
                SearchFieldKind.User => [.. await Each(values, v => UserIdAsync(field, v, span))],
                SearchFieldKind.Priority => [.. values.Select(v => (object)Priority(field, v, span))],
                SearchFieldKind.Number => [.. values.Select(v => (object)Number(field, v, span))],
                SearchFieldKind.Hours => [.. values.Select(v => (object)Minutes(field, v, span))],
                SearchFieldKind.Sprint => [.. (await SprintIdsAsync(field, values, span)).Cast<object>()],
                SearchFieldKind.CardRef => [.. await Each(values, v => CardIdAsync(field, v, span))],
                SearchFieldKind.CalendarDate => [.. values.Select(v => (object)Day(field, v, span, calendar: true))],
                SearchFieldKind.Instant => [.. values.Select(v => (object)Day(field, v, span, calendar: false))],
                _ => throw new ArgumentOutOfRangeException(nameof(field), field.Kind, "Unknown field kind."),
            };
            return new FieldCondition(target, op, resolved);
        }

        /// <summary>
        /// A plugin field, its values read as leniently as its stored values are (D6). On <c>in</c>,
        /// a value that does not read as the field's type still matches stored text that is exactly
        /// it, which is how an odd stored value, or an option the plugin has since renamed, is found.
        /// A comparison needs a value of the type: a number, a day, or one of the options.
        /// </summary>
        private CardCondition PluginCondition(
            SearchFieldDefinition field, PluginValueRef target, SearchOperator op, List<string> values, TextSpan span)
        {
            if (op == SearchOperator.Has)
            {
                return new PluginFieldCondition(target, op, []);
            }
            if (op == SearchOperator.In && values.Any(v => IsNone(v) && !SearchFields.IsOption(field, v)))
            {
                CardCondition empty = new NotCondition(new PluginFieldCondition(target, SearchOperator.Has, []));
                var rest = values.Where(v => !IsNone(v) || SearchFields.IsOption(field, v)).ToList();
                return rest.Count == 0
                    ? empty
                    : new AnyCondition([empty, PluginCondition(field, target, op, rest, span)]);
            }

            IReadOnlyList<object> resolved = (target.Type, op) switch
            {
                (PluginValueType.Number, SearchOperator.In) =>
                    [.. values.Select(v => PluginNumber(v) is { } number ? number : (object)v)],
                (PluginValueType.Day, SearchOperator.In) =>
                    [.. values.Select(v => ParseDay(v) is { } day ? IsoDay(day) : v)],
                (_, SearchOperator.In or SearchOperator.Contains) => [.. values],
                (PluginValueType.Number, _) => [.. values.Select(v => (object)(PluginNumber(v)
                    ?? throw new ApiErrorException(SearchErrors.InvalidValue(field.Key, v, span.At, span.Length))))],
                (PluginValueType.Day, _) => [.. values.Select(v => IsoDay(ParseDay(v)
                    ?? throw new ApiErrorException(SearchErrors.InvalidValue(field.Key, v, span.At, span.Length))))],
                (PluginValueType.Option, _) => [.. values.Select(v => (object)(target.Rank(v)
                    ?? throw new ApiErrorException(SearchErrors.InvalidValue(field.Key, v, span.At, span.Length))))],
                _ => throw new ArgumentOutOfRangeException(nameof(op), op, $"{field.Key} does not take {op}."),
            };
            return new PluginFieldCondition(target, op, resolved);
        }

        /// <summary>
        /// The <c>is:</c> shorthands (D2). Several are alternatives: <c>is:blocked,flagged</c>.
        /// </summary>
        private CardCondition IsCondition(List<string> values, TextSpan span)
        {
            var conditions = values.Select(v => v.ToLowerInvariant() switch
            {
                "open" => Not(Has(CardSearchField.Completed)),
                "closed" => Has(CardSearchField.Completed),
                "blocked" => new FieldCondition(CardSearchField.Blocked, SearchOperator.In, [true]),
                "flagged" => new FieldCondition(CardSearchField.Flagged, SearchOperator.In, [true]),
                "overdue" => new AllCondition(
                [
                    Not(Has(CardSearchField.Completed)),
                    new FieldCondition(CardSearchField.Due, SearchOperator.LessThan, [CalendarDay(scope.Today)]),
                ]),
                "unestimated" => Not(Has(CardSearchField.Points)),
                _ => throw new ApiErrorException(SearchErrors.InvalidValue(SearchFields.IsKey, v, span.At, span.Length)),
            }).ToList();
            return conditions.Count == 1 ? conditions[0] : new AnyCondition(conditions);

            static CardCondition Has(CardSearchField field) => new FieldCondition(field, SearchOperator.Has, []);
            static CardCondition Not(CardCondition condition) => new NotCondition(condition);
        }

        // ------------------------------------------------------------------ lookups

        public SearchFieldDefinition FindField(string? key, TextSpan span)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new ApiErrorException(SearchErrors.IncompleteClause("a condition"));
            }
            if (scope.Fields.Find(key) is { } field)
            {
                return field;
            }
            throw new ApiErrorException(scope.Fields.Suggest(key) is { } suggestion
                ? SearchErrors.UnknownFieldSuggestion(key, suggestion, span.At, span.Length)
                : SearchErrors.UnknownField(key, span.At, span.Length));
        }

        private async Task<Project> ProjectAsync(SearchFieldDefinition field, string key, TextSpan span)
        {
            _projectsByKey ??= (await resolver.Projects.GetByIdsAsync(scope.ProjectIds))
                .ToDictionary(p => p.Key, StringComparer.OrdinalIgnoreCase);
            return _projectsByKey.GetValueOrDefault(key)
                ?? throw new ApiErrorException(SearchErrors.UnknownValue(field.Key, key, span.At, span.Length));
        }

        /// <summary>
        /// Type names match ignoring case and spacing, so <c>programEpic</c> and <c>"program epic"</c>
        /// both name Program Epic. A custom name can belong to types in several projects; all of them
        /// match, and the scope keeps the results to projects the caller reads.
        /// </summary>
        private async Task<IEnumerable<long>> TypeIdsAsync(SearchFieldDefinition field, List<string> names, TextSpan span)
        {
            if (_typeIdsByName is null)
            {
                var custom = await resolver.CardTypes.GetCustomAsync();
                _typeIdsByName = BuiltInCardTypes.All.Select(t => (t.Name, t.Id))
                    .Concat(custom.Select(t => (t.Name, t.Id)))
                    .GroupBy(t => Squash(t.Name))
                    .ToDictionary(g => g.Key, g => g.Select(t => t.Id).ToList());
            }
            return names.SelectMany(name => _typeIdsByName.GetValueOrDefault(Squash(name))
                ?? throw new ApiErrorException(SearchErrors.UnknownValue(field.Key, name, span.At, span.Length)))
                .Distinct();
        }

        /// <summary>
        /// Tags are kept as first typed, so "regression" also has to find "Regression". Each value
        /// becomes every stored spelling it matches ignoring case. A tag no card has matches
        /// nothing rather than being an error: tags are free-form, and an unused one is normal.
        /// </summary>
        private async Task<IEnumerable<object>> TagSpellingsAsync(List<string> values)
        {
            _tags ??= await resolver.Cards.GetTagsAsync(scope.ProjectIds);
            return values
                .SelectMany(v => _tags.Where(t => t.Equals(v, StringComparison.OrdinalIgnoreCase)))
                .Distinct()
                .Cast<object>();
        }

        private async Task<IEnumerable<long>> SprintIdsAsync(SearchFieldDefinition field, List<string> names, TextSpan span)
        {
            _sprints ??= await resolver.Sprints.GetByProjectIdsAsync(scope.ProjectIds);
            return names.SelectMany(name =>
            {
                // "current" with no active sprint is a real answer - nothing is current - not an error.
                if (name.Equals("current", StringComparison.OrdinalIgnoreCase))
                {
                    return _sprints.Where(s => s.IsActive).Select(s => s.Id);
                }
                var matching = _sprints.Where(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
                return matching.Count > 0
                    ? matching.Select(s => s.Id)
                    : throw new ApiErrorException(SearchErrors.UnknownValue(field.Key, name, span.At, span.Length));
            }).Distinct();
        }

        private async Task<object> UserIdAsync(SearchFieldDefinition field, string value, TextSpan span)
        {
            if (value.Equals("me", StringComparison.OrdinalIgnoreCase))
            {
                return scope.UserId
                    ?? throw new ApiErrorException(SearchErrors.UnknownValue(field.Key, value, span.At, span.Length));
            }
            var user = await resolver.Users.GetByUsernameOrEmailAsync(value)
                ?? throw new ApiErrorException(SearchErrors.UnknownValue(field.Key, value, span.At, span.Length));
            return user.Id;
        }

        /// <summary>
        /// A card records its creator by username (<c>CreatedByName</c>), not by id, so that is what
        /// <c>creator:</c> compares.
        /// </summary>
        private async Task<object> UsernameAsync(SearchFieldDefinition field, string value, TextSpan span)
        {
            if (value.Equals("me", StringComparison.OrdinalIgnoreCase))
            {
                if (_myUsername is null && scope.UserId is { } me)
                {
                    _myUsername = (await resolver.Users.GetByIdAsync(me))?.Username;
                }
                return _myUsername
                    ?? throw new ApiErrorException(SearchErrors.UnknownValue(field.Key, value, span.At, span.Length));
            }
            var user = await resolver.Users.GetByUsernameOrEmailAsync(value)
                ?? throw new ApiErrorException(SearchErrors.UnknownValue(field.Key, value, span.At, span.Length));
            return user.Username;
        }

        private async Task<object> CardIdAsync(SearchFieldDefinition field, string value, TextSpan span)
        {
            var match = CardRef().Match(value);
            if (!match.Success)
            {
                throw new ApiErrorException(SearchErrors.InvalidValue(field.Key, value, span.At, span.Length));
            }
            var project = await ProjectAsync(field, match.Groups["key"].Value, span);
            var card = int.TryParse(match.Groups["number"].Value, CultureInfo.InvariantCulture, out var number)
                ? await resolver.Cards.GetByProjectAndNumberAsync(project.Id, number)
                : null;
            return card is { IsDeleted: false }
                ? card.Id
                : throw new ApiErrorException(SearchErrors.UnknownValue(field.Key, value, span.At, span.Length));
        }

        // ------------------------------------------------------------------ values

        private static long Priority(SearchFieldDefinition field, string value, TextSpan span) => Squash(value) switch
        {
            "veryhigh" or "5" => 5,
            "high" or "4" => 4,
            "medium" or "3" => 3,
            "low" or "2" => 2,
            "verylow" or "1" => 1,
            _ => throw new ApiErrorException(SearchErrors.InvalidValue(field.Key, value, span.At, span.Length)),
        };

        private static int Number(SearchFieldDefinition field, string value, TextSpan span) =>
            int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                ? number
                : throw new ApiErrorException(SearchErrors.InvalidValue(field.Key, value, span.At, span.Length));

        /// <summary>
        /// A plugin's number as typed, in the invariant form its stored values compare in.
        /// </summary>
        private static decimal? PluginNumber(string value) =>
            decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
                ? number
                : null;

        private static string IsoDay(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        /// <summary>
        /// Hours as typed (<c>spent:&gt;1.5</c>), in the minutes they are stored as.
        /// </summary>
        private static int Minutes(SearchFieldDefinition field, string value, TextSpan span) =>
            decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var hours)
                && hours <= int.MaxValue / 60
                ? (int)Math.Round(hours * 60)
                : throw new ApiErrorException(SearchErrors.InvalidValue(field.Key, value, span.At, span.Length));

        /// <summary>
        /// A day, as the UTC range it covers for this kind of date (<see cref="DateRange"/>).
        /// </summary>
        private DateRange Day(SearchFieldDefinition field, string value, TextSpan span, bool calendar)
        {
            var day = ParseDay(value)
                ?? throw new ApiErrorException(SearchErrors.InvalidValue(field.Key, value, span.At, span.Length));
            return calendar ? CalendarDay(day) : LocalDay(day);
        }

        private DateOnly? ParseDay(string value)
        {
            if (value.Equals("today", StringComparison.OrdinalIgnoreCase))
            {
                return scope.Today;
            }
            var relative = RelativeDay().Match(value);
            if (relative.Success)
            {
                var amount = int.Parse(relative.Groups["amount"].Value, CultureInfo.InvariantCulture)
                    * (relative.Groups["sign"].Value == "-" ? -1 : 1);
                return relative.Groups["unit"].Value.ToLowerInvariant() switch
                {
                    "d" => scope.Today.AddDays(amount),
                    "w" => scope.Today.AddDays(7 * amount),
                    _ => scope.Today.AddMonths(amount),
                };
            }
            return DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? date
                : null;
        }

        /// <summary>
        /// A calendar day as stored: midnight to midnight UTC, wherever the person searching is.
        /// </summary>
        private static DateRange CalendarDay(DateOnly day) => new(
            day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            day.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));

        /// <summary>
        /// A day where the person searching is, as the UTC instants it runs between.
        /// </summary>
        private DateRange LocalDay(DateOnly day) => new(LocalMidnight(day), LocalMidnight(day.AddDays(1)));

        private DateTime LocalMidnight(DateOnly day)
        {
            var local = day.ToDateTime(TimeOnly.MinValue);
            // A few zones change their clocks at midnight, so that day's midnight never happens.
            // The day then starts at the first time that does.
            while (scope.TimeZone.IsInvalidTime(local))
            {
                local = local.AddMinutes(30);
            }
            return TimeZoneInfo.ConvertTimeToUtc(local, scope.TimeZone);
        }

        private TextSpan SpanOf(SearchNodeDto node) =>
            spans is not null && spans.TryGetValue(node, out var span) ? span : TextSpan.None;

        private static async Task<List<object>> Each<T>(IEnumerable<string> values, Func<string, Task<T>> resolve)
        {
            var resolved = new List<object>();
            foreach (var value in values)
            {
                resolved.Add((await resolve(value))!);
            }
            return resolved;
        }
    }

    private static bool IsNone(string value) => value.Equals("none", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Where a plugin field is stored and how its text reads, or null for a core field.
    /// </summary>
    private static PluginValueRef? PluginTarget(SearchFieldDefinition field) => field.Plugin is not { } plugin
        ? null
        : new PluginValueRef(
            plugin.Contributor.Key,
            plugin.Declared.Key,
            field.Kind switch
            {
                SearchFieldKind.Number => PluginValueType.Number,
                SearchFieldKind.CalendarDate => PluginValueType.Day,
                SearchFieldKind.Select => PluginValueType.Option,
                _ => PluginValueType.Text,
            },
            plugin.Declared.Options ?? [],
            plugin.ProjectIds);

    /// <summary>
    /// A name with case, spaces, hyphens and underscores removed, for names a person types in
    /// several spellings ("Program Epic", programEpic, program-epic).
    /// </summary>
    private static string Squash(string name) =>
        string.Concat(name.Where(c => !char.IsWhiteSpace(c) && c is not '-' and not '_').Select(char.ToLowerInvariant));

    [GeneratedRegex("^(?<key>[A-Za-z][A-Za-z0-9]*)-(?<number>[0-9]+)$")]
    private static partial Regex CardRef();

    [GeneratedRegex("^(?<sign>[+-])(?<amount>[0-9]{1,4})(?<unit>[dwmDWM])$")]
    private static partial Regex RelativeDay();
}
