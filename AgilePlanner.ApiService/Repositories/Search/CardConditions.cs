using System.Collections.Generic;

namespace AgilePlanner.ApiService.Repositories.Search
{
    /// <summary>
    /// A test a card passes or fails, as a tree: groups of conditions down to single fields.
    /// </summary>
    /// <remarks>
    /// Every value is already resolved to what is stored (ids, lowercased names, UTC ranges), so
    /// the repository never looks anything up. Resolving is the search service's job.
    /// </remarks>
    public abstract record CardCondition;

    /// <summary>
    /// Every one of the conditions holds.
    /// </summary>
    public sealed record AllCondition(IReadOnlyList<CardCondition> Conditions) : CardCondition;

    /// <summary>
    /// At least one of the conditions holds.
    /// </summary>
    public sealed record AnyCondition(IReadOnlyList<CardCondition> Conditions) : CardCondition;

    /// <summary>
    /// The condition does not hold.
    /// </summary>
    public sealed record NotCondition(CardCondition Condition) : CardCondition;

    /// <summary>
    /// One field compared with its values.
    /// </summary>
    /// <remarks>
    /// The values' type is the field's: <c>long</c> ids, <c>Guid</c> user ids, <c>int</c>
    /// numbers, <c>string</c> text and names, <see cref="DateRange"/> days. <see cref="CardSearchCompiler"/>
    /// casts them, so a value of the wrong type is a bug in whatever built the condition.
    /// </remarks>
    public sealed record FieldCondition(CardSearchField Field, SearchOperator Operator, IReadOnlyList<object> Values)
        : CardCondition;
}
