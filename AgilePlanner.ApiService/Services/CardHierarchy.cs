using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// The pure legality rule for the work-item parent hierarchy (<see cref="Card.ParentId"/>):
/// which types may be a subtask parent, and of what. Kept separate from the DB orchestration in
/// <see cref="CardService"/> so it can be unit-tested. See Specs/CardTypes.md (D2/D6).
/// </summary>
public static class CardHierarchy
{
    /// <summary>
    /// Whether <paramref name="child"/> may be parented (as a subtask) under
    /// <paramref name="parent"/>. The parent must be a <b>schedulable container</b> — i.e. a
    /// work item that can hold children (a Task) — which is what keeps subtasks off epics and
    /// markers (they aren't schedulable, so epic membership stays on EpicId). Level-monotonic:
    /// the child must sit strictly below the parent, so a task can't be a subtask of a task.
    /// </summary>
    public static bool CanParent(CardTypeInfo child, CardTypeInfo parent)
    {
        if (!parent.CanContainChildren || !parent.Schedulable)
        {
            return false;
        }
        // Markers have no level and never participate in the hierarchy.
        if (child.Level is not int childLevel || parent.Level is not int parentLevel)
        {
            return false;
        }
        return childLevel < parentLevel;
    }
}
