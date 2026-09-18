using System;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// Join entity between a project and a user, carrying the user's role on that project.
/// A user must have a membership row before they can access a project's data; project
/// admins manage these rows.
/// </summary>
public class ProjectMember
{
    public long ProjectId { get; set; }
    public Guid UserId { get; set; }
    public ProjectRole Role { get; set; } = ProjectRole.Member;

    public Project Project { get; set; } = default!;
    public User User { get; set; } = default!;
}

public enum ProjectRole
{
    /// <summary>
    /// Can view the project and work with cards/sprints.
    /// </summary>
    Member = 0,

    /// <summary>
    /// Can additionally configure boards and manage members/roles.
    /// </summary>
    Admin = 1,

    /// <summary>
    /// Read-only: sees everything in the project but cannot change anything.
    /// </summary>
    Observer = 2,
}
