using AgilePlanner.DataAccess.PlannerContext.Entities.Account;
using System.Collections.Generic;
using System.Text.Json;
namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

public class Project : AuditableEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>
    /// Short uppercase identifier used in card references like "AGP-42".
    /// </summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// Whether deleted cards are archived (soft-deleted) or removed permanently.
    /// Null inherits from the parent project chain; the ultimate default is archive.
    /// </summary>
    public bool? ArchiveDeletedCards { get; set; }

    /// <summary>
    /// Ask before closing a work item outside the board. null = inherit; default ON.
    /// </summary>
    public bool? ConfirmDirectClose { get; set; }

    /// <summary>
    /// The workflow style of the project. Acts as a starting template: it drives the
    /// default board columns and seeds the feature flags below at creation. The flags are the
    /// live configuration afterwards - admins can toggle them in project settings.
    /// </summary>
    public ProjectType Type { get; set; } = ProjectType.Kanban;

    public bool EnableSprints { get; set; } = true;
    public bool EnableEpics { get; set; } = true;
    public bool EnableStoryPoints { get; set; } = true;
    public bool EnableReports { get; set; } = true;

    /// <summary>
    /// When true, board drops into a column at its WIP limit are blocked, not just flagged.
    /// </summary>
    public bool EnforceWipLimits { get; set; }

    /// <summary>
    /// Timeline (Gantt) planning of epics and tasks by start/due dates.
    /// </summary>
    public bool EnableGantt { get; set; } = true;

    /// <summary>
    /// Test plan documents (test procedures) under /projects/{id}/testplans.
    /// </summary>
    public bool EnableTestPlans { get; set; } = true;

    /// <summary>
    /// The dependency graph under /projects/{id}/dependencies, and its shortcuts on the planning,
    /// sprint and epic pages and in the card editor.
    /// </summary>
    public bool EnableDependencies { get; set; } = true;

    /// <summary>
    /// Type given to newly created cards (e.g. Bug for issue trackers).
    /// </summary>
    public CardType DefaultCardType { get; set; } = CardType.Task;

    /// <summary>
    /// When true (the default), any signed-in user can view the project read-only;
    /// when false it is visible to project members only.
    /// </summary>
    public bool IsPublic { get; set; } = true;

    /// <summary>
    /// Comma-separated names of plugins turned off for this project. Empty (the
    /// default) leaves every system-enabled plugin available; a system-disabled plugin is
    /// off everywhere regardless.
    /// </summary>
    public string DisabledPlugins { get; set; } = string.Empty;

    public long? ParentProjectId { get; set; }
    public JsonDocument? Settings { get; set; }
    public JsonDocument? PluginConfig { get; set; }
    public ICollection<Board> Boards { get; set; } = [];
    public ICollection<User> Users { get; set; } = [];
}