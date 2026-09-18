using AgilePlanner.DataAccess.PlannerContext.Entities;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// A test plan document: the procedures used to verify a project's work, living alongside the
/// requirements they check and the work items they cover. Test plans join the reference graph
/// as nodes ("agileplanner://testplan/{id}"), so they can link to the requirements they
/// verify and the cards/PRs they exercise. Feature-gated per project (EnableTestPlans).
/// </summary>
public class TestPlan : AuditableEntity
{
    public long ProjectId { get; set; }
    public Project Project { get; set; } = default!;

    /// <summary>
    /// Per-project sequence number; displayed as "TST-{Number}".
    /// </summary>
    public int Number { get; set; }

    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Markdown body: preconditions, test steps, expected results.
    /// </summary>
    public string Body { get; set; } = string.Empty;

    /// <summary>
    /// Lifecycle state: "draft", "ready", "in-progress", "passed", "failed".
    /// Freeform so future workflows can extend it without a migration.
    /// </summary>
    public string Status { get; set; } = "draft";
}
