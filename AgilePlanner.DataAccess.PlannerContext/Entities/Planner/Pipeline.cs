using AgilePlanner.DataAccess.PlannerContext.Entities;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// A CI/CD pipeline definition (Jenkinsfile) maintained as a first-class project artifact.
/// Pipelines join the reference graph ("agileplanner://pipeline/{id}"), so they can link to
/// the Jenkins job that runs them, the Gitea repository they build, and the work items or
/// requirements they deliver.
/// </summary>
public class Pipeline : AuditableEntity
{
    public long ProjectId { get; set; }
    public Project Project { get; set; } = default!;

    /// <summary>Per-project sequence number; displayed as "PL-{Number}".</summary>
    public int Number { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>The pipeline definition — declarative Jenkinsfile (Groovy) text.</summary>
    public string Definition { get; set; } = string.Empty;

    /// <summary>Browser URL of the pipeline's OWN CI job, once it has been provisioned by a run.
    /// Each pipeline gets an independent job so its run history and status are its own (not shared
    /// across pipelines). Null until the pipeline has been run at least once.</summary>
    public string? JobUrl { get; set; }
}
