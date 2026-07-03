using System.Text.Json;
namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

public class Board : AuditableEntity
{
    public long ProjectId { get; set; }
    public Project Project { get; set; } = default!;
    public string Name { get; set; } = string.Empty;
    public JsonDocument? Settings { get; set; }
    public JsonDocument? PluginConfig { get; set; }
}