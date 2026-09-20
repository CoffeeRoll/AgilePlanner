using System;
using AgilePlanner.DataAccess.PlannerContext.Entities.Account;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// A user's star on a project, pinning it to the top of their dashboard. Purely a personal
/// shortcut - it conveys no access of its own, so a favorite only remains meaningful while
/// the user can still see the project (see ProjectService.UpdateAsync, which prunes stars
/// held by users who lose access when a project turns private).
/// </summary>
public class ProjectFavorite
{
    public long ProjectId { get; set; }
    public Guid UserId { get; set; }

    /// <summary>
    /// When it was starred - the dashboard lists newest favorites first.
    /// </summary>
    public DateTime CreatedAt { get; set; }

    public Project Project { get; set; } = default!;
    public User User { get; set; } = default!;
}
