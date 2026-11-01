using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Text.RegularExpressions;

namespace AgilePlanner.ApiService.Repositories.Search
{
    /// <summary>
    /// Turns a <see cref="CardCondition"/> into one EF Core predicate, and sort keys into an order
    /// (Specs/AdvancedSearch.md D5).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every condition becomes an expression over <see cref="Card"/>, and EF Core turns the whole
    /// tree into parameterized SQL. No SQL text is assembled here, and a field is only ever one of
    /// <see cref="CardSearchField"/>'s members, so nothing a person types can name a column or reach
    /// the SQL as anything but a parameter.
    /// </para>
    /// <para>
    /// Values are captured in closures rather than written in as constants, which is what makes EF
    /// send them as parameters: one query plan per shape of search, not one per value.
    /// </para>
    /// </remarks>
    public sealed class CardSearchCompiler(ApplicationDbContext context)
    {
        /// <summary>
        /// Whether the provider reads plugin state in SQL, as jsonb. Otherwise it runs queries in
        /// .NET, and plugin values are read there (<see cref="PluginValues"/>).
        /// </summary>
        private readonly bool _jsonb = context.Database.IsNpgsql();

        public Expression<Func<Card, bool>> Compile(CardCondition condition) => condition switch
        {
            AllCondition all => all.Conditions.Count == 0
                ? _ => true
                : all.Conditions.Select(Compile).Aggregate(And),
            AnyCondition any => any.Conditions.Count == 0
                ? _ => false
                : any.Conditions.Select(Compile).Aggregate(Or),
            NotCondition not => Not(Compile(not.Condition)),
            FieldCondition field => Field(field),
            PluginFieldCondition plugin => Plugin(plugin),
            _ => throw new ArgumentOutOfRangeException(nameof(condition), condition, "Unknown condition."),
        };

        private Expression<Func<Card, bool>> Field(FieldCondition f) => f.Field switch
        {
            CardSearchField.Text => AnyOf(f.Values.Cast<string>().Select(TitleOrNumber)),
            CardSearchField.Title => Text(f, c => c.Title),
            CardSearchField.Description => Text(f, c => c.Description),
            CardSearchField.BlockedReason => Text(f, c => c.BlockedReason),
            CardSearchField.Comment => Comment(f),

            CardSearchField.Ref => Ids(f, ids => c => ids.Contains(c.Id)),
            CardSearchField.Project => Ids(f, ids => c => ids.Contains(c.ProjectId)),
            CardSearchField.Type => Ids(f, ids => c => ids.Contains(c.CardTypeId)),
            CardSearchField.State => Names(f, names => c => names.Contains(c.State.ToLower())),
            CardSearchField.Creator => Names(f, names => c => names.Contains(c.CreatedByName.ToLower())),
            CardSearchField.Assignee => f.Operator == SearchOperator.Has
                ? c => c.AssignedUserId != null
                : Values<Guid>(f, ids => c => c.AssignedUserId != null && ids.Contains(c.AssignedUserId.Value)),

            CardSearchField.Sprint => OptionalId(f, c => c.SprintId),
            CardSearchField.Epic => OptionalId(f, c => c.EpicId),
            CardSearchField.Parent => OptionalId(f, c => c.ParentId),
            CardSearchField.ProgramEpic => OptionalId(f, c => c.ProgramEpicId),
            CardSearchField.Linked => Linked(f),

            // Tag values arrive as the exact spellings stored, so a plain Contains matches them:
            // a lambda over the elements of the array is a shape EF cannot always translate.
            CardSearchField.Tag => f.Operator == SearchOperator.Has
                ? c => c.Tags.Any()
                : AnyOf(f.Values.Cast<string>().Select(tag => (Expression<Func<Card, bool>>)(c => c.Tags.Contains(tag)))),

            CardSearchField.Priority => Ordered(f, c => c.Priority),
            CardSearchField.Points => Ordered(f, c => c.StoryPoints),
            CardSearchField.Estimate => Ordered(f, c => c.AllocatedMinutes),
            CardSearchField.Spent => Ordered(f, c => c.SpentMinutes),

            CardSearchField.Start => Dates(f, c => c.StartDate),
            CardSearchField.Due => Dates(f, c => c.DueDate),
            CardSearchField.Completed => Dates(f, c => c.CompletedAt),
            CardSearchField.Created => Dates(f, c => c.CreatedAt),
            CardSearchField.Updated => Dates(f, c => c.UpdatedAt),

            CardSearchField.Flagged => Values<bool>(f, flags => c => flags.Contains(c.IsFlagged)),
            CardSearchField.Blocked => Values<bool>(f, flags => c => flags.Contains(c.IsBlocked)),

            _ => throw new ArgumentOutOfRangeException(nameof(f), f.Field, "Unknown search field."),
        };

        // ------------------------------------------------------------------ fields by kind

        /// <summary>
        /// Free text: the title contains it, or it ends in a card's number ("AGP-42" or "42"). The
        /// same match the search page's term has always made.
        /// </summary>
        private static Expression<Func<Card, bool>> TitleOrNumber(string value)
        {
            var text = value.Trim().ToLowerInvariant();
            var dash = text.LastIndexOf('-');
            int? number = int.TryParse(dash >= 0 ? text[(dash + 1)..] : text, out var parsed) ? parsed : null;
            return c => c.Title.ToLower().Contains(text) || (number != null && c.Number == number);
        }

        private static Expression<Func<Card, bool>> Text(FieldCondition f, Expression<Func<Card, string?>> field)
        {
            if (f.Operator == SearchOperator.Has)
            {
                return On(field, v => v != null && v != "");
            }
            return AnyOf(f.Values.Cast<string>().Select(value =>
            {
                var lowered = value.ToLowerInvariant();
                return On(field, v => v != null && v.ToLower().Contains(lowered));
            }));
        }

        private Expression<Func<Card, bool>> Comment(FieldCondition f)
        {
            var comments = context.Set<CardComment>();
            if (f.Operator == SearchOperator.Has)
            {
                return c => comments.Any(m => m.CardId == c.Id && !m.IsDeleted);
            }
            return AnyOf(f.Values.Cast<string>().Select(value =>
            {
                var lowered = value.ToLowerInvariant();
                return (Expression<Func<Card, bool>>)(c =>
                    comments.Any(m => m.CardId == c.Id && !m.IsDeleted && m.Body.ToLower().Contains(lowered)));
            }));
        }

        private Expression<Func<Card, bool>> Linked(FieldCondition f)
        {
            var links = context.Set<CardLink>();
            if (f.Operator == SearchOperator.Has)
            {
                return c => links.Any(l => l.SourceCardId == c.Id || l.TargetCardId == c.Id);
            }
            var ids = f.Values.Cast<long>().ToList();
            return c => links.Any(l =>
                (l.SourceCardId == c.Id && ids.Contains(l.TargetCardId))
                || (l.TargetCardId == c.Id && ids.Contains(l.SourceCardId)));
        }

        private static Expression<Func<Card, bool>> OptionalId(FieldCondition f, Expression<Func<Card, long?>> field)
        {
            if (f.Operator == SearchOperator.Has)
            {
                return On(field, v => v != null);
            }
            var ids = f.Values.Cast<long>().ToList();
            return On(field, v => v != null && ids.Contains(v.Value));
        }

        private static Expression<Func<Card, bool>> Ordered(FieldCondition f, Expression<Func<Card, int?>> field)
        {
            var values = f.Values.Cast<int>().ToList();
            var first = values.FirstOrDefault();
            var last = values.LastOrDefault();
            return f.Operator switch
            {
                SearchOperator.In => On(field, v => v != null && values.Contains(v.Value)),
                SearchOperator.GreaterThan => On(field, v => v > first),
                SearchOperator.GreaterOrEqual => On(field, v => v >= first),
                SearchOperator.LessThan => On(field, v => v < first),
                SearchOperator.LessOrEqual => On(field, v => v <= first),
                SearchOperator.Between => On(field, v => v >= first && v <= last),
                SearchOperator.Has => On(field, v => v != null),
                _ => throw Unsupported(f),
            };
        }

        private static Expression<Func<Card, bool>> Ordered(FieldCondition f, Expression<Func<Card, decimal?>> field)
        {
            var values = f.Values.Cast<decimal>().ToList();
            var first = values.FirstOrDefault();
            var last = values.LastOrDefault();
            return f.Operator switch
            {
                SearchOperator.In => On(field, v => v != null && values.Contains(v.Value)),
                SearchOperator.GreaterThan => On(field, v => v > first),
                SearchOperator.GreaterOrEqual => On(field, v => v >= first),
                SearchOperator.LessThan => On(field, v => v < first),
                SearchOperator.LessOrEqual => On(field, v => v <= first),
                SearchOperator.Between => On(field, v => v >= first && v <= last),
                SearchOperator.Has => On(field, v => v != null),
                _ => throw Unsupported(f),
            };
        }

        private static Expression<Func<Card, bool>> Ordered(FieldCondition f, Expression<Func<Card, long?>> field)
        {
            var values = f.Values.Cast<long>().ToList();
            var first = values.FirstOrDefault();
            var last = values.LastOrDefault();
            return f.Operator switch
            {
                SearchOperator.In => On(field, v => v != null && values.Contains(v.Value)),
                SearchOperator.GreaterThan => On(field, v => v > first),
                SearchOperator.GreaterOrEqual => On(field, v => v >= first),
                SearchOperator.LessThan => On(field, v => v < first),
                SearchOperator.LessOrEqual => On(field, v => v <= first),
                SearchOperator.Between => On(field, v => v >= first && v <= last),
                SearchOperator.Has => On(field, v => v != null),
                _ => throw Unsupported(f),
            };
        }

        /// <summary>
        /// Dates compared by day. A value is a <see cref="DateRange"/> covering that day, so "after"
        /// means from the end of the day and "before" means before its start.
        /// </summary>
        private static Expression<Func<Card, bool>> Dates(FieldCondition f, Expression<Func<Card, DateTime?>> field)
        {
            var days = f.Values.Cast<DateRange>().ToList();
            var first = days.FirstOrDefault();
            var last = days.LastOrDefault();
            return f.Operator switch
            {
                SearchOperator.In => AnyOf(days.Select(day =>
                {
                    var (from, until) = (day.From, day.Until);
                    return On(field, v => v >= from && v < until);
                })),
                SearchOperator.GreaterThan => On(field, v => v >= first.Until),
                SearchOperator.GreaterOrEqual => On(field, v => v >= first.From),
                SearchOperator.LessThan => On(field, v => v < first.From),
                SearchOperator.LessOrEqual => On(field, v => v < first.Until),
                SearchOperator.Between => On(field, v => v >= first.From && v < last.Until),
                SearchOperator.Has => On(field, v => v != null),
                _ => throw Unsupported(f),
            };
        }

        private static Expression<Func<Card, DateTime?>> Dates(Expression<Func<Card, DateTime>> field) =>
            Expression.Lambda<Func<Card, DateTime?>>(Expression.Convert(field.Body, typeof(DateTime?)), field.Parameters);

        private static Expression<Func<Card, bool>> Dates(FieldCondition f, Expression<Func<Card, DateTime>> field) =>
            Dates(f, Dates(field));

        private static Expression<Func<Card, bool>> Ids(
            FieldCondition f, Func<List<long>, Expression<Func<Card, bool>>> build) => Values(f, build);

        private static Expression<Func<Card, bool>> Names(
            FieldCondition f, Func<List<string>, Expression<Func<Card, bool>>> build) =>
            build(f.Values.Cast<string>().Select(v => v.ToLowerInvariant()).ToList());

        private static Expression<Func<Card, bool>> Values<T>(
            FieldCondition f, Func<List<T>, Expression<Func<Card, bool>>> build) =>
            build(f.Values.Cast<T>().ToList());

        private static ArgumentOutOfRangeException Unsupported(FieldCondition f) =>
            new(nameof(f), f.Operator, $"{f.Field} does not take {f.Operator}.");

        // ------------------------------------------------------------------ plugin fields

        /// <summary>
        /// A plugin field, tested only in the projects where its plugin is enabled. Everywhere else
        /// it counts as empty, which a negated clause then matches, as it would any empty field.
        /// </summary>
        private Expression<Func<Card, bool>> Plugin(PluginFieldCondition f)
        {
            var projects = f.Field.ProjectIds.ToList();
            return And(c => projects.Contains(c.ProjectId), PluginTest(f));
        }

        private Expression<Func<Card, bool>> PluginTest(PluginFieldCondition f)
        {
            var text = StoredText(f.Field);
            switch (f.Operator)
            {
                case SearchOperator.Has:
                    return On(text, v => v != null && v != "");
                case SearchOperator.Contains:
                    return AnyOf(f.Values.Cast<string>().Select(value =>
                    {
                        var lowered = value.ToLowerInvariant();
                        return On(text, v => v != null && v.ToLower().Contains(lowered));
                    }));
                case SearchOperator.In:
                {
                    // Matched as names are, ignoring case. A number also matches any stored text
                    // that reads as the same number, so 12.5 finds "12.50".
                    var names = f.Values.OfType<string>().Select(v => v.ToLowerInvariant()).ToList();
                    var numbers = f.Values.OfType<decimal>().ToList();
                    var byText = On(text, v => v != null && names.Contains(v.ToLower()));
                    return numbers.Count == 0
                        ? byText
                        : Or(byText, On(StoredNumber(f.Field), n => n != null && numbers.Contains(n.Value)));
                }
            }

            // A comparison: only stored text that reads as the field's type takes part.
            var compared = new FieldCondition(CardSearchField.Plugin, f.Operator, f.Values);
            return f.Field.Type switch
            {
                PluginValueType.Number => Ordered(compared, StoredNumber(f.Field)),
                PluginValueType.Option => Ordered(compared, OptionRank(f.Field)),
                PluginValueType.Day => Days(compared, StoredDay(f.Field)),
                _ => throw Unsupported(compared),
            };
        }

        /// <summary>
        /// ISO days compared as text, which is date order for text in that one form.
        /// </summary>
        private static Expression<Func<Card, bool>> Days(FieldCondition f, Expression<Func<Card, string?>> day)
        {
            var first = (string)f.Values[0];
            var last = (string)f.Values[^1];
            return f.Operator switch
            {
                SearchOperator.GreaterThan => On(day, d => d != null && string.Compare(d, first) > 0),
                SearchOperator.GreaterOrEqual => On(day, d => d != null && string.Compare(d, first) >= 0),
                SearchOperator.LessThan => On(day, d => d != null && string.Compare(d, first) < 0),
                SearchOperator.LessOrEqual => On(day, d => d != null && string.Compare(d, first) <= 0),
                SearchOperator.Between => On(day, d => d != null && string.Compare(d, first) >= 0 && string.Compare(d, last) <= 0),
                _ => throw Unsupported(f),
            };
        }

        /// <summary>
        /// The field's stored text, or null. On PostgreSQL this is
        /// <c>"PluginState" -&gt; 'section' -&gt;&gt; 'key'</c>, which is null for anything missing.
        /// </summary>
        private Expression<Func<Card, string?>> StoredText(PluginValueRef field)
        {
            var section = field.Section;
            var key = field.Key;
            return _jsonb
                ? c => c.PluginState!.RootElement.GetProperty(section).GetProperty(key).GetString()
                : c => PluginValues.Read(c.PluginState, section, key);
        }

        /// <summary>
        /// The number the stored text reads as, or null. A guarded cast: the CASE casts only text
        /// that already has a number's form, so no stored value can make the query fail.
        /// </summary>
        private Expression<Func<Card, decimal?>> StoredNumber(PluginValueRef field) => _jsonb
            ? Map(StoredText(field), v => v != null && Regex.IsMatch(v, PluginValues.NumberPattern) ? Convert.ToDecimal(v) : (decimal?)null)
            : Map(StoredText(field), v => PluginValues.Number(v));

        /// <summary>
        /// The stored text when it is an ISO day, or null.
        /// </summary>
        private Expression<Func<Card, string?>> StoredDay(PluginValueRef field) =>
            Map(StoredText(field), v => v != null && Regex.IsMatch(v, PluginValues.DayPattern) ? v : null);

        /// <summary>
        /// Where the stored text ranks among a select's options (<see cref="PluginValueRef.Rank"/>),
        /// or null when it is none of them.
        /// </summary>
        private Expression<Func<Card, int?>> OptionRank(PluginValueRef field)
        {
            var text = StoredText(field);
            var lowered = Expression.Call(text.Body, nameof(string.ToLower), Type.EmptyTypes);
            Expression rank = Expression.Constant(null, typeof(int?));
            foreach (var option in field.Options.Reverse())
            {
                rank = Expression.Condition(
                    Expression.Equal(lowered, Expression.Constant(option.ToLowerInvariant())),
                    Expression.Constant(field.Rank(option), typeof(int?)),
                    rank);
            }
            var known = Expression.Condition(
                Expression.NotEqual(text.Body, Expression.Constant(null, typeof(string))),
                rank,
                Expression.Constant(null, typeof(int?)));
            return Expression.Lambda<Func<Card, int?>>(known, text.Parameters);
        }

        // ------------------------------------------------------------------ sorting

        /// <summary>
        /// The order for these keys, then the card id, so that pages never overlap or skip.
        /// </summary>
        /// <remarks>
        /// A key whose value can be empty sorts its empty rows last in both directions: a search
        /// sorted by due date wants the undated work at the end either way, not at the top when the
        /// direction flips. The assignee is sorted by the name the results show, first name falling
        /// back to username, which needs the user row: the subquery is written inline because a
        /// lambda held in a variable would be a delegate EF cannot translate.
        /// </remarks>
        public IOrderedQueryable<Card> Order(IQueryable<Card> query, IReadOnlyList<CardSortKey> keys)
        {
            IOrderedQueryable<Card>? ordered = null;
            foreach (var key in keys.Count > 0 ? keys : [new CardSortKey(CardSearchField.Updated, Descending: true)])
            {
                ordered = By(ordered ?? query, ordered is null, key);
            }
            return ordered!.ThenBy(c => c.Id);
        }

        private IOrderedQueryable<Card> By(IQueryable<Card> query, bool first, CardSortKey key)
        {
            var d = key.Descending;
            var users = context.Users;
            return key.Field switch
            {
                CardSearchField.Ref => Then(Then(query, first, c => c.ProjectId, d), false, c => c.Number, d),
                CardSearchField.Type => Then(query, first, c => c.CardTypeId, d),
                CardSearchField.State => Then(query, first, c => c.State, d),
                CardSearchField.Title => Then(query, first, c => c.Title, d),
                CardSearchField.Created => Then(query, first, c => c.CreatedAt, d),
                CardSearchField.Updated => Then(query, first, c => c.UpdatedAt, d),
                CardSearchField.Assignee => Then(
                    Then(
                        Then(query, first, c => c.AssignedUserId == null, false),
                        false,
                        c => users.Where(u => u.Id == c.AssignedUserId).Select(u => u.FirstName ?? u.Username).FirstOrDefault(),
                        d),
                    false,
                    c => users.Where(u => u.Id == c.AssignedUserId).Select(u => u.LastName).FirstOrDefault(),
                    d),
                CardSearchField.Priority => EmptyLast(query, first, c => c.Priority, d),
                CardSearchField.Points => EmptyLast(query, first, c => c.StoryPoints, d),
                CardSearchField.Estimate => EmptyLast(query, first, c => c.AllocatedMinutes, d),
                CardSearchField.Spent => EmptyLast(query, first, c => c.SpentMinutes, d),
                CardSearchField.Start => EmptyLast(query, first, c => c.StartDate, d),
                CardSearchField.Due => EmptyLast(query, first, c => c.DueDate, d),
                CardSearchField.Completed => EmptyLast(query, first, c => c.CompletedAt, d),
                CardSearchField.Plugin => PluginOrder(query, first, key.Plugin!, d),
                _ => throw new ArgumentOutOfRangeException(nameof(key), key.Field, "Not a sortable field."),
            };
        }

        private static IOrderedQueryable<Card> EmptyLast<TKey>(
            IQueryable<Card> query, bool first, Expression<Func<Card, TKey?>> key, bool descending)
            where TKey : struct
        {
            var empty = Expression.Lambda<Func<Card, bool>>(
                Expression.Equal(key.Body, Expression.Constant(null, typeof(TKey?))), key.Parameters);
            return Then(Then(query, first, empty, false), false, key, descending);
        }

        private static IOrderedQueryable<Card> EmptyLast(
            IQueryable<Card> query, bool first, Expression<Func<Card, string?>> key, bool descending)
        {
            var empty = Expression.Lambda<Func<Card, bool>>(
                Expression.Equal(key.Body, Expression.Constant(null, typeof(string))), key.Parameters);
            return Then(Then(query, first, empty, false), false, key, descending);
        }

        /// <summary>
        /// A plugin field's order: numbers numerically, days as days, a select's options by rank.
        /// Text that does not read as the type sorts with the empty values, last, and so does every
        /// card in a project where the plugin is off.
        /// </summary>
        private IOrderedQueryable<Card> PluginOrder(IQueryable<Card> query, bool first, PluginValueRef field, bool descending)
        {
            var projects = field.ProjectIds.ToList();
            Expression<Func<Card, bool>> enabled = c => projects.Contains(c.ProjectId);
            return field.Type switch
            {
                PluginValueType.Number => EmptyLast(query, first, Gated(enabled, StoredNumber(field)), descending),
                PluginValueType.Option => EmptyLast(query, first, Gated(enabled, OptionRank(field)), descending),
                PluginValueType.Day => EmptyLast(query, first, Gated(enabled, StoredDay(field)), descending),
                _ => throw new ArgumentOutOfRangeException(nameof(field), field.Type, "Not a sortable plugin field."),
            };
        }

        /// <summary>
        /// A value where a test holds, and null everywhere else.
        /// </summary>
        private static Expression<Func<Card, T>> Gated<T>(Expression<Func<Card, bool>> test, Expression<Func<Card, T>> value)
        {
            var body = new Substitute(value.Parameters[0], test.Parameters[0]).Visit(value.Body)!;
            return Expression.Lambda<Func<Card, T>>(
                Expression.Condition(test.Body, body, Expression.Constant(null, typeof(T))), test.Parameters);
        }

        private static IOrderedQueryable<Card> Then<TKey>(
            IQueryable<Card> query, bool first, Expression<Func<Card, TKey>> key, bool descending)
        {
            if (first)
            {
                return descending ? query.OrderByDescending(key) : query.OrderBy(key);
            }
            var ordered = (IOrderedQueryable<Card>)query;
            return descending ? ordered.ThenByDescending(key) : ordered.ThenBy(key);
        }

        // ------------------------------------------------------------------ composing

        /// <summary>
        /// A test on one field, written against the field's value: <c>On(c =&gt; c.DueDate, v =&gt; v &lt; x)</c>
        /// is <c>c =&gt; c.DueDate &lt; x</c>.
        /// </summary>
        private static Expression<Func<Card, bool>> On<T>(Expression<Func<Card, T>> field, Expression<Func<T, bool>> test) =>
            Expression.Lambda<Func<Card, bool>>(
                new Substitute(test.Parameters[0], field.Body).Visit(test.Body)!, field.Parameters);

        /// <summary>
        /// A value worked out from a field's value: <c>Map(c =&gt; c.X, v =&gt; f(v))</c> is
        /// <c>c =&gt; f(c.X)</c>.
        /// </summary>
        private static Expression<Func<Card, TResult>> Map<T, TResult>(
            Expression<Func<Card, T>> field, Expression<Func<T, TResult>> map) =>
            Expression.Lambda<Func<Card, TResult>>(
                new Substitute(map.Parameters[0], field.Body).Visit(map.Body)!, field.Parameters);

        private static Expression<Func<Card, bool>> AnyOf(IEnumerable<Expression<Func<Card, bool>>> tests)
        {
            var list = tests.ToList();
            return list.Count == 0 ? _ => false : list.Aggregate(Or);
        }

        private static Expression<Func<Card, bool>> And(Expression<Func<Card, bool>> a, Expression<Func<Card, bool>> b) =>
            Combine(a, b, Expression.AndAlso);

        private static Expression<Func<Card, bool>> Or(Expression<Func<Card, bool>> a, Expression<Func<Card, bool>> b) =>
            Combine(a, b, Expression.OrElse);

        private static Expression<Func<Card, bool>> Not(Expression<Func<Card, bool>> a) =>
            Expression.Lambda<Func<Card, bool>>(Expression.Not(a.Body), a.Parameters);

        private static Expression<Func<Card, bool>> Combine(
            Expression<Func<Card, bool>> a,
            Expression<Func<Card, bool>> b,
            Func<Expression, Expression, BinaryExpression> join)
        {
            var right = new Substitute(b.Parameters[0], a.Parameters[0]).Visit(b.Body)!;
            return Expression.Lambda<Func<Card, bool>>(join(a.Body, right), a.Parameters);
        }

        /// <summary>
        /// Replaces one expression with another wherever it appears: here, one lambda's parameter
        /// with another's, so two predicates over a card can share one parameter. Visiting a
        /// non-null node never returns null, which is what the two <c>!</c> above rely on.
        /// </summary>
        private sealed class Substitute(Expression from, Expression to) : ExpressionVisitor
        {
            public override Expression? Visit(Expression? node) => node == from ? to : base.Visit(node);
        }
    }
}
