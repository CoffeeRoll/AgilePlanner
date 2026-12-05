namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// One column of a <see cref="PlanningLayout"/>: the backlog, the sprints, or the containers on a
/// level.
/// </summary>
/// <remarks>
/// A row rather than JSON on the layout, so a level column holds its level by a foreign key: a
/// level deleted takes the column with it instead of leaving an id that names nothing. That can
/// leave a gap in the positions, so a column has an id of its own and the positions only order
/// them.
/// </remarks>
public class PlanningLayoutColumn
{
    public long Id { get; set; }

    public long LayoutId { get; set; }

    /// <summary>
    /// The column's place from the left: lower is further left.
    /// </summary>
    public int Position { get; set; }

    /// <summary>
    /// One of <see cref="PlanningColumnKinds"/>.
    /// </summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>
    /// The level a level column shows; null for the others.
    /// </summary>
    public long? LevelId { get; set; }
}
