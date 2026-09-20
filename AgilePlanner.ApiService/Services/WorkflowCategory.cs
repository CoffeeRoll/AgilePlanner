using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// The broad category a workflow state belongs to: New, InProgress or Done.
/// </summary>
/// <remarks>
/// Derived rather than stored, because a workflow here is a NAME and a position - there is no
/// category column, and adding one to serve an export would be a schema change in service of a file
/// format. The derivation is exact for the part that matters: every workflow is bracketed by the
/// fixed "New" and "Closed" states, and a card is complete exactly when it is in "Closed". What sits
/// between them is in progress by construction.
///
/// This is what lets a state resolve across projects at all (Specs/ImportExport.md): names differ
/// between teams far more than categories do, so one team's "Awaiting QA" can land in another's
/// "In Review" rather than being dumped back into the first column.
/// </remarks>
public static class WorkflowCategory
{
    public const string New = "New";
    public const string InProgress = "InProgress";
    public const string Done = "Done";

    public static string Of(string? stateName)
    {
        if (string.Equals(stateName, WorkflowState.NewName, StringComparison.OrdinalIgnoreCase))
        {
            return New;
        }
        return string.Equals(stateName, WorkflowState.ClosedName, StringComparison.OrdinalIgnoreCase)
            ? Done
            : InProgress;
    }
}
