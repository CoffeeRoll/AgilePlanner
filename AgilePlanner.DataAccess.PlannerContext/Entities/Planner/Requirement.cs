using AgilePlanner.DataAccess.PlannerContext.Entities;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// A requirement document: a first-class, versionable statement of WHAT must be built,
/// living alongside (not inside) the work items that implement it. Requirements join the
/// reference graph as nodes ("agileplanner://requirement/{id}"), so they can link to the
/// documentation pages that elaborate them and the cards/PRs that implement them.
/// </summary>
public class Requirement : AuditableEntity
{
    public long ProjectId { get; set; }
    public Project Project { get; set; } = default!;

    /// <summary>
    /// Per-project sequence number; displayed as "REQ-{Number}".
    /// </summary>
    public int Number { get; set; }

    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Markdown body: description, acceptance criteria, rationale.
    /// </summary>
    public string Body { get; set; } = string.Empty;

    /// <summary>
    /// Lifecycle state: "draft", "in-review", "approved", "implemented", "obsolete".
    /// Freeform so future workflows can extend it without a migration.
    /// </summary>
    public string Status { get; set; } = "draft";
}
