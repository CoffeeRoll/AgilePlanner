using System;
using System.Text.Json;
namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

public class AuditEntry
{
    public long Id { get; set; }
    public string EntityName { get; set; } = string.Empty;
    public long EntityId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
    public JsonDocument Changes { get; set; } = default!;
}