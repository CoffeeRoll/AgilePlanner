using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

namespace AgilePlanner.ApiService.Repositories.Search
{
    /// <summary>
    /// What search conditions and orders are built from: expressions over a card, which EF Core
    /// turns into parameterized SQL.
    /// </summary>
    /// <remarks>
    /// Values are captured in closures rather than written in as constants, which is what makes EF
    /// send them as parameters: one query plan per shape of search, not one per value.
    /// </remarks>
    internal static class CardExpressions
    {
        /// <summary>
        /// A test on one property, written against its value: <c>On(c =&gt; c.DueDate, v =&gt; v &lt; x)</c>
        /// is <c>c =&gt; c.DueDate &lt; x</c>.
        /// </summary>
        public static Expression<Func<Card, bool>> On<T>(Expression<Func<Card, T>> property, Expression<Func<T, bool>> test) =>
            Map(property, test);

        /// <summary>
        /// A value worked out from a property's value: <c>Map(c =&gt; c.X, v =&gt; f(v))</c> is
        /// <c>c =&gt; f(c.X)</c>.
        /// </summary>
        public static Expression<Func<Card, TResult>> Map<T, TResult>(
            Expression<Func<Card, T>> property, Expression<Func<T, TResult>> map) =>
            Expression.Lambda<Func<Card, TResult>>(
                new Substitute(map.Parameters[0], property.Body).Visit(map.Body)!, property.Parameters);

        public static Expression<Func<Card, bool>> AnyOf(IEnumerable<Expression<Func<Card, bool>>> tests)
        {
            var list = tests.ToList();
            return list.Count == 0 ? _ => false : list.Aggregate(Or);
        }

        public static Expression<Func<Card, bool>> And(Expression<Func<Card, bool>> a, Expression<Func<Card, bool>> b) =>
            Combine(a, b, Expression.AndAlso);

        public static Expression<Func<Card, bool>> Or(Expression<Func<Card, bool>> a, Expression<Func<Card, bool>> b) =>
            Combine(a, b, Expression.OrElse);

        public static Expression<Func<Card, bool>> Not(Expression<Func<Card, bool>> a) =>
            Expression.Lambda<Func<Card, bool>>(Expression.Not(a.Body), a.Parameters);

        /// <summary>
        /// A value where a test holds, and null everywhere else.
        /// </summary>
        public static Expression<Func<Card, T>> Gated<T>(Expression<Func<Card, bool>> test, Expression<Func<Card, T>> value)
        {
            var body = new Substitute(value.Parameters[0], test.Parameters[0]).Visit(value.Body)!;
            return Expression.Lambda<Func<Card, T>>(
                Expression.Condition(test.Body, body, Expression.Constant(null, typeof(T))), test.Parameters);
        }

        public static Expression<Func<Card, DateTime?>> Nullable(Expression<Func<Card, DateTime>> property) =>
            Expression.Lambda<Func<Card, DateTime?>>(Expression.Convert(property.Body, typeof(DateTime?)), property.Parameters);

        // ------------------------------------------------------------------ comparisons

        public static Expression<Func<Card, bool>> Ordered(
            SearchOperator op, IReadOnlyList<object> values, Expression<Func<Card, int?>> property)
        {
            var typed = values.Cast<int>().ToList();
            var first = typed.FirstOrDefault();
            var last = typed.LastOrDefault();
            return op switch
            {
                SearchOperator.In => On(property, v => v != null && typed.Contains(v.Value)),
                SearchOperator.GreaterThan => On(property, v => v > first),
                SearchOperator.GreaterOrEqual => On(property, v => v >= first),
                SearchOperator.LessThan => On(property, v => v < first),
                SearchOperator.LessOrEqual => On(property, v => v <= first),
                SearchOperator.Between => On(property, v => v >= first && v <= last),
                SearchOperator.Has => On(property, v => v != null),
                _ => throw NotAComparison(op),
            };
        }

        public static Expression<Func<Card, bool>> Ordered(
            SearchOperator op, IReadOnlyList<object> values, Expression<Func<Card, long?>> property)
        {
            var typed = values.Cast<long>().ToList();
            var first = typed.FirstOrDefault();
            var last = typed.LastOrDefault();
            return op switch
            {
                SearchOperator.In => On(property, v => v != null && typed.Contains(v.Value)),
                SearchOperator.GreaterThan => On(property, v => v > first),
                SearchOperator.GreaterOrEqual => On(property, v => v >= first),
                SearchOperator.LessThan => On(property, v => v < first),
                SearchOperator.LessOrEqual => On(property, v => v <= first),
                SearchOperator.Between => On(property, v => v >= first && v <= last),
                SearchOperator.Has => On(property, v => v != null),
                _ => throw NotAComparison(op),
            };
        }

        public static Expression<Func<Card, bool>> Ordered(
            SearchOperator op, IReadOnlyList<object> values, Expression<Func<Card, decimal?>> property)
        {
            var typed = values.Cast<decimal>().ToList();
            var first = typed.FirstOrDefault();
            var last = typed.LastOrDefault();
            return op switch
            {
                SearchOperator.In => On(property, v => v != null && typed.Contains(v.Value)),
                SearchOperator.GreaterThan => On(property, v => v > first),
                SearchOperator.GreaterOrEqual => On(property, v => v >= first),
                SearchOperator.LessThan => On(property, v => v < first),
                SearchOperator.LessOrEqual => On(property, v => v <= first),
                SearchOperator.Between => On(property, v => v >= first && v <= last),
                SearchOperator.Has => On(property, v => v != null),
                _ => throw NotAComparison(op),
            };
        }

        /// <summary>
        /// Dates compared by day. A value is a <see cref="DateRange"/> covering that day, so "after"
        /// means from the end of the day and "before" means before its start.
        /// </summary>
        public static Expression<Func<Card, bool>> Dates(
            SearchOperator op, IReadOnlyList<object> values, Expression<Func<Card, DateTime?>> property)
        {
            var days = values.Cast<DateRange>().ToList();
            var first = days.FirstOrDefault();
            var last = days.LastOrDefault();
            return op switch
            {
                SearchOperator.In => AnyOf(days.Select(day =>
                {
                    var (from, until) = (day.From, day.Until);
                    return On(property, v => v >= from && v < until);
                })),
                SearchOperator.GreaterThan => On(property, v => v >= first.Until),
                SearchOperator.GreaterOrEqual => On(property, v => v >= first.From),
                SearchOperator.LessThan => On(property, v => v < first.From),
                SearchOperator.LessOrEqual => On(property, v => v < first.Until),
                SearchOperator.Between => On(property, v => v >= first.From && v < last.Until),
                SearchOperator.Has => On(property, v => v != null),
                _ => throw NotAComparison(op),
            };
        }

        private static ArgumentOutOfRangeException NotAComparison(SearchOperator op) =>
            new(nameof(op), op, "Not an operator an ordered value takes.");

        // ------------------------------------------------------------------ orders

        public static IOrderedQueryable<Card> Then<TKey>(
            IQueryable<Card> query, bool first, Expression<Func<Card, TKey>> key, bool descending)
        {
            if (first)
            {
                return descending ? query.OrderByDescending(key) : query.OrderBy(key);
            }
            var ordered = (IOrderedQueryable<Card>)query;
            return descending ? ordered.ThenByDescending(key) : ordered.ThenBy(key);
        }

        /// <summary>
        /// An order with the empty values last in both directions: a search sorted by due date wants
        /// the undated work at the end either way, not at the top when the direction flips.
        /// </summary>
        public static IOrderedQueryable<Card> EmptyLast<TKey>(
            IQueryable<Card> query, bool first, Expression<Func<Card, TKey?>> key, bool descending)
            where TKey : struct
        {
            var empty = Expression.Lambda<Func<Card, bool>>(
                Expression.Equal(key.Body, Expression.Constant(null, typeof(TKey?))), key.Parameters);
            return Then(Then(query, first, empty, false), false, key, descending);
        }

        public static IOrderedQueryable<Card> EmptyLast(
            IQueryable<Card> query, bool first, Expression<Func<Card, string?>> key, bool descending)
        {
            var empty = Expression.Lambda<Func<Card, bool>>(
                Expression.Equal(key.Body, Expression.Constant(null, typeof(string))), key.Parameters);
            return Then(Then(query, first, empty, false), false, key, descending);
        }

        // ------------------------------------------------------------------ composing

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
        /// non-null node never returns null, which is what the <c>!</c> above rely on.
        /// </summary>
        private sealed class Substitute(Expression from, Expression to) : ExpressionVisitor
        {
            public override Expression? Visit(Expression? node) => node == from ? to : base.Visit(node);
        }
    }
}
