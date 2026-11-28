using System;
using System.Collections.Generic;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// A saved arrangement of the planning page: a name and one to three columns
/// (Specs/PlanningLayouts.md, "Layouts on the planning page").
/// </summary>
/// <remarks>
/// A layout names levels, never projects, sprints or cards, so the same one works in every
/// project. It is personal while <see cref="ProjectId"/> is null, seen by its owner everywhere; a
/// project admin can share it with one project, where everyone sees it and the project's admins
/// can change it.
/// </remarks>
public class PlanningLayout
{
    public const int NameMaxLength = 80;
    public const int MaxColumns = 3;

    /// <summary>
    /// How many personal layouts one user can keep, and how many one project can share.
    /// </summary>
    public const int MaxLayouts = 25;

    public long Id { get; set; }

    /// <summary>
    /// Who made it. A shared layout stays theirs.
    /// </summary>
    public Guid OwnerUserId { get; set; }

    /// <summary>
    /// The project it is shared with; null while it is personal.
    /// </summary>
    public long? ProjectId { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Where it sits in its owner's list, or in its project's.
    /// </summary>
    public int SortOrder { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public List<PlanningLayoutColumn> Columns { get; set; } = [];
}
