using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using System.Collections.Generic;
using System.Text.Json;
namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

public class Project : AuditableEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>Short uppercase identifier used in card references like "AGP-42".</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Whether deleted cards are archived (soft-deleted) or removed permanently.
    /// Null inherits from the parent project chain; the ultimate default is archive.</summary>
    public bool? ArchiveDeletedCards { get; set; }

    /// <summary>The workflow style of the project; drives the default board template.</summary>
    public ProjectType Type { get; set; } = ProjectType.Kanban;

    public long? ParentProjectId { get; set; }
    public JsonDocument? Settings { get; set; }
    public JsonDocument? PluginConfig { get; set; }
    public ICollection<Board> Boards { get; set; } = [];
    public ICollection<User> Users { get; set; } = [];
}