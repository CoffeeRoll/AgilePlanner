using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// The things about a card that something else follows from: its state, its sprint, and the
/// container it sits in. Taken before a change, and compared with the card after it.
/// </summary>
/// <remarks>
/// Everything <see cref="CardChanges"/> does after a save is decided by that comparison, so this
/// is the whole list of what a write can set in motion. A rule that came to depend on another
/// field would add it here.
/// </remarks>
public readonly record struct CardFacts(string? State, long? SprintId, long? ParentId)
{
    /// <summary>
    /// A card that is not there: before it is created, or after it is removed. It has no state,
    /// is in no sprint and in no container, so a card arriving is compared against nothing and a
    /// card leaving is compared with nothing.
    /// </summary>
    public static readonly CardFacts Absent;

    public static CardFacts Of(Card card) => new(card.State, card.SprintId, card.ParentId);

    /// <summary>
    /// The cards whose completion follows this one's: its parent, when it has one. That parent's
    /// own parent follows in turn, when the parent changes.
    /// </summary>
    public IReadOnlyList<long> Containers => ParentId is long parent ? [parent] : [];
}
