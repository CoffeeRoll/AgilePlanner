namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// The workflow style of a project. Drives which board template (default columns)
/// is provisioned and which features (e.g. sprints) are surfaced in the UI.
/// </summary>
public enum ProjectType
{
    /// <summary>
    /// Continuous flow board with a backlog. No sprints.
    /// </summary>
    Kanban = 0,

    /// <summary>
    /// Sprint-based delivery. The board reflects the active sprint.
    /// </summary>
    Scrum = 1,

    /// <summary>
    /// Sequential phases (requirements, design, implementation, verification...).
    /// </summary>
    Waterfall = 2,

    /// <summary>
    /// Lightweight issue/ticket tracking (open, in progress, resolved, closed).
    /// </summary>
    IssueTracker = 3,

    /// <summary>
    /// A blank to-do / in-progress / done board for any other kind of work.
    /// </summary>
    Generic = 4,

    /// <summary>
    /// An enterprise program: a pure planning/visibility environment that parents other
    /// projects and programs. No boards, sprints, or backlog - its work items are Program
    /// Epics and Milestones planned on the program timeline, and its dashboard rolls up
    /// child project progress (by tasks completed).
    /// </summary>
    Program = 5,
}
