using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using static AgilePlanner.ApiService.Repositories.Search.CardExpressions;

namespace AgilePlanner.ApiService.Repositories.Search
{
    /// <summary>
    /// Turns a <see cref="CardCondition"/> into one EF Core predicate, and sort keys into an order
    /// (Specs/AdvancedSearch.md D5).
    /// </summary>
    /// <remarks>
    /// Every condition becomes an expression over <see cref="Card"/>, and EF Core turns the whole
    /// tree into parameterized SQL. No SQL text is assembled here. Each field compiles its own
    /// conditions and order (<see cref="CardSearchField"/>); this joins them.
    /// </remarks>
    public sealed class CardSearchCompiler(ApplicationDbContext context)
    {
        public Expression<Func<Card, bool>> Compile(CardCondition condition) => condition switch
        {
            AllCondition all => all.Conditions.Count == 0
                ? _ => true
                : all.Conditions.Select(Compile).Aggregate(And),
            AnyCondition any => any.Conditions.Count == 0
                ? _ => false
                : any.Conditions.Select(Compile).Aggregate(Or),
            NotCondition not => Not(Compile(not.Condition)),
            FieldCondition field => field.Field.Compile(field.Operator, field.Values, context),
            _ => throw new ArgumentOutOfRangeException(nameof(condition), condition, "Unknown condition."),
        };

        /// <summary>
        /// The order for these keys, then the card id, so that pages never overlap or skip. With no
        /// keys, most recently updated first.
        /// </summary>
        public IOrderedQueryable<Card> Order(IQueryable<Card> query, IReadOnlyList<CardSortKey> keys)
        {
            IOrderedQueryable<Card>? ordered = null;
            foreach (var key in keys.Count > 0 ? keys : [new CardSortKey(CardSearchField.Updated, Descending: true)])
            {
                ordered = key.Field.Order(ordered ?? query, ordered is null, key.Descending, context);
            }
            return ordered!.ThenBy(c => c.Id);
        }
    }
}
