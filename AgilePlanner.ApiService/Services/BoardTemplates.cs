using System.Collections.Generic;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// Default column layouts for each project workflow style. Used to provision a
/// ready-to-use board when a project is created, so the product supports many
/// kinds of projects out of the box rather than being kanban-only.
/// </summary>
public static class BoardTemplates
{
    public static IReadOnlyList<string> ColumnsFor(ProjectType type) => type switch
    {
        ProjectType.Scrum => ["To Do", "In Progress", "In Review", "Done"],
        ProjectType.Waterfall => ["Requirements", "Design", "Implementation", "Verification", "Maintenance"],
        ProjectType.IssueTracker => ["Open", "In Progress", "Resolved", "Closed"],
        ProjectType.Generic => ["To Do", "In Progress", "Done"],
        // Kanban (and anything else) gets a backlog-style flow.
        _ => ["Backlog", "To Do", "In Progress", "Done"],
    };

    /// <summary>
    /// Default state mapping for a template column: the first column shows "New"
    /// (where every card starts), the last shows "Closed" (complete), the rest represent a
    /// state named after themselves.
    /// </summary>
    public static string MappedStateFor(int index, int count, string name) =>
        index == 0 ? WorkflowState.NewName
        : index == count - 1 ? WorkflowState.ClosedName
        : name;
}
