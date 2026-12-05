using System.Collections.Generic;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// What a planning layout's column can show.
/// </summary>
/// <remarks>
/// Strings rather than an enum, as the column is persisted: the stored value is the declared one,
/// and renaming it is visibly a data migration.
/// </remarks>
public static class PlanningColumnKinds
{
    /// <summary>
    /// Open work in no sprint.
    /// </summary>
    public const string Backlog = "backlog";

    /// <summary>
    /// The sprints, or the boards of a project with sprints off.
    /// </summary>
    public const string Sprints = "sprints";

    /// <summary>
    /// The containers on one level, each a bucket.
    /// </summary>
    public const string Level = "level";

    public static readonly IReadOnlySet<string> All = new HashSet<string> { Backlog, Sprints, Level };
}
