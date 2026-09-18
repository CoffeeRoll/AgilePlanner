using System.Text.Json;
namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

public class Board : AuditableEntity
{
    public long ProjectId { get; set; }
    public Project Project { get; set; } = default!;

    /// <summary>
    /// When set, the board for that sprint (its own columns). Null is the project-level
    /// board that unifies active sprints / the backlog. A "board" on a non-sprint project is just
    /// a dateless sprint, so it uses this same per-sprint board.
    /// </summary>
    public long? SprintId { get; set; }

    public string Name { get; set; } = string.Empty;
    public JsonDocument? Settings { get; set; }
    public JsonDocument? PluginConfig { get; set; }
}