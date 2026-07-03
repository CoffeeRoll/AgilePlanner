namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

public class BoardColumn
{
    public long Id { get; set; }
    public long BoardId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Position { get; set; }
    public int? WipLimit { get; set; }
}