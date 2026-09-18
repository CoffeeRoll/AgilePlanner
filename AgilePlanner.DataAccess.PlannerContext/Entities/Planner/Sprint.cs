using System;
using AgilePlanner.DataAccess.PlannerContext.Entities;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// A time-boxed iteration belonging to a project. For Scrum projects the board
/// shows the cards in the project's active sprint; everything else lives in the backlog.
/// </summary>
public class Sprint : AuditableEntity
{
    public long ProjectId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Goal { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }

    /// <summary>
    /// Only one sprint per project should be active at a time.
    /// </summary>
    public bool IsActive { get; set; }

    public SprintStatus Status { get; set; } = SprintStatus.Planned;

    /// <summary>
    /// Total story points committed, captured when the sprint is completed, so reports
    /// keep the original scope even after incomplete items are carried back to the backlog.
    /// </summary>
    public int? CommittedPoints { get; set; }

    public DateTime? CompletedAt { get; set; }
}

public enum SprintStatus
{
    Planned = 0,
    Active = 1,
    Completed = 2,
}
