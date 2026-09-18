using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using AgilePlanner.Dtos.Planner;
using System;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Pure program-planning rules shared by the card validation and reporting paths (and unit
/// tested directly - keep these free of repositories and I/O).
/// </summary>
public static class ProgramPlanning
{
    /// <summary>
    /// True when the child's dates fall outside the parent range. Open bounds
    /// constrain nothing: a parent without a start accepts any child start, and a child
    /// without dates can't be outside anything.
    /// </summary>
    public static bool OutsideRange(DateTime? parentStart, DateTime? parentDue, DateTime? start, DateTime? due)
        => (parentStart is DateTime ps && start is DateTime cs && cs < ps)
        || (parentDue is DateTime pd && due is DateTime cd && cd > pd);

    /// <summary>
    /// Behind schedule: past due and not completed (a card due TODAY is not yet
    /// overdue). Pass midnight UTC as <paramref name="today"/>.
    /// </summary>
    public static bool IsOverdue(DateTime? dueDate, DateTime? completedAt, DateTime today)
        => completedAt is null && dueDate is DateTime due && due < today;

    /// <summary>
    /// Folds one card into a program-report row: non-epic, non-milestone types count as
    /// tasks; Epics and ProgramEpics as epics; Milestones track completion/overdue counts
    /// and elect the EARLIEST incomplete dated milestone as "next" (even when overdue -
    /// that's exactly the one that needs attention).
    /// </summary>
    public static void Apply(ProgramReportRowDto row, Card card, DateTime today)
    {
        var completed = card.CompletedAt != null;
        var overdue = IsOverdue(card.DueDate, card.CompletedAt, today);
        switch (card.BuiltInType)
        {
            case CardType.Epic:
            case CardType.ProgramEpic:
                row.TotalEpics++;
                if (completed) { row.CompletedEpics++; }
                if (overdue) { row.OverdueEpics++; }
                break;
            case CardType.Milestone:
                row.TotalMilestones++;
                if (completed) { row.CompletedMilestones++; }
                if (overdue) { row.OverdueMilestones++; }
                if (!completed && card.DueDate is DateTime d &&
                    (row.NextMilestoneDate is null || d < row.NextMilestoneDate))
                {
                    row.NextMilestoneTitle = card.Title;
                    row.NextMilestoneDate = d;
                    row.NextMilestoneOverdue = d < today;
                }
                break;
            default:
                row.TotalTasks++;
                if (completed) { row.DoneTasks++; }
                break;
        }
    }
}
