using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Linq;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Which card types may hold which: the one rule for <see cref="Card.ParentId"/>, kept apart from
/// the database work in <see cref="CardParents"/> so it can be tested on its own. See
/// Specs/CardHierarchy.md, "One parent".
/// </summary>
/// <remarks>
/// <para>
/// No parent chain can loop back on itself. Inside a project every step up raises the level's rank,
/// so a chain cannot return to where it started. Across projects a parent is only ever in the
/// parent program, and the program tree has no loops, so a chain can go up it but never down.
/// </para>
/// <para>
/// Across a program boundary the parent may be on the same level as the child: a program epic in a
/// child program sits under one in its parent program, both on the Program Epic level.
/// </para>
/// </remarks>
public static class CardHierarchy
{
    /// <summary>
    /// Whether a card of type <paramref name="child"/> may sit under a card of type
    /// <paramref name="parent"/> that is at <paramref name="place"/>.
    /// </summary>
    public static bool CanParent(CardTypeInfo child, CardTypeInfo parent, ParentPlace place)
    {
        // Work holds a checklist, not cards, and a marker holds nothing.
        if (parent.Kind != CardTypeKind.Container || parent.Level is not int parentRank)
        {
            return false;
        }
        if (parent.AllowedChildTypeIds.Count > 0 && !parent.AllowedChildTypeIds.Contains(child.Id))
        {
            return false;
        }

        // A marker may mark a container's work, in its own project. It counts as nothing there.
        if (child.Kind == CardTypeKind.Marker)
        {
            return place == ParentPlace.SameProject;
        }
        var childRank = child.Level!.Value;

        return place switch
        {
            ParentPlace.SameProject => RanksFit(childRank, parentRank, place),
            ParentPlace.ParentProgram =>
                parent.Scope is CardTypeScope.Program or CardTypeScope.Both && RanksFit(childRank, parentRank, place),
            _ => false,
        };
    }

    /// <summary>
    /// Whether a parent on <paramref name="parentRank"/> is high enough for a child on
    /// <paramref name="childRank"/>: above it in a project, at or above it across a program boundary.
    /// The part of the rule a change of level can break; an allowed-children list is forward-only.
    /// </summary>
    public static bool RanksFit(int childRank, int parentRank, ParentPlace place) => place switch
    {
        ParentPlace.SameProject => parentRank > childRank,
        ParentPlace.ParentProgram => parentRank >= childRank,
        _ => false,
    };
}
