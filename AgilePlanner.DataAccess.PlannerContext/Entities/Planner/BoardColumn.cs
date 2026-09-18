namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

public class BoardColumn
{
    public long Id { get; set; }
    public long BoardId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Position { get; set; }
    public int? WipLimit { get; set; }

    /// <summary>
    /// The workflow state this column represents. The board places cards by state:
    /// a card shows in the column whose MappedState equals its State. Defaults to the
    /// column's name when not set explicitly.
    /// </summary>
    public string? MappedState { get; set; }
}
