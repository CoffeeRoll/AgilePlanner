using AgilePlanner.DataAccess.PlannerContext.Entities;
using System;
using System.Collections.Generic;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// One manual execution of a test plan. Runs SNAPSHOT the plan's steps at start time (see
/// <see cref="TestRunStep"/>), so editing the plan later never rewrites what was actually
/// executed. Runs join the reference graph ("agileplanner://testrun/{id}", refs "RUN-{n}"
/// per project) so work items can reference the run that verified them.
/// </summary>
public class TestRun : AuditableEntity
{
    public long TestPlanId { get; set; }
    public TestPlan TestPlan { get; set; } = default!;

    /// <summary>
    /// Denormalized for project-scoped queries and per-project run numbering.
    /// </summary>
    public long ProjectId { get; set; }

    /// <summary>
    /// Per-project sequence number; displayed as "RUN-{Number}".
    /// </summary>
    public int Number { get; set; }

    /// <summary>
    /// Overall outcome: "in-progress", "passed", "failed", "partial", "aborted".
    /// Freeform so future workflows can extend it; set by the tester when completing.
    /// </summary>
    public string Status { get; set; } = "in-progress";

    /// <summary>
    /// Set when the run leaves "in-progress".
    /// </summary>
    public DateTime? CompletedAt { get; set; }

    /// <summary>
    /// Tester's closing remarks.
    /// </summary>
    public string? Notes { get; set; }

    public ICollection<TestRunStep> Steps { get; set; } = [];
}
