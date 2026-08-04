using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System.Collections.Generic;
using System.Linq;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// The pure decision behind completion rollup: given a container's children and its current
/// state, what state should it hold? Kept separate from the orchestration in
/// <see cref="CardService"/> (which loads children and persists) so the rule is unit-testable.
/// </summary>
public static class CardRollup
{
    /// <summary>
    /// The state a rollup container should move to, or <c>null</c> when it should stay put.
    /// Closes when it has children and all are closed; reopens (to "New") when any child is open;
    /// an empty container never auto-closes or reopens.
    /// </summary>
    public static string? ResolveState(IReadOnlyCollection<string> childStates, string currentState)
    {
        if (childStates.Count == 0)
        {
            return null;
        }

        var allClosed = childStates.All(s => s == WorkflowState.ClosedName);
        var isClosed = currentState == WorkflowState.ClosedName;
        if (allClosed == isClosed)
        {
            return null; // already in the right state
        }

        return allClosed ? WorkflowState.ClosedName : WorkflowState.NewName;
    }
}
