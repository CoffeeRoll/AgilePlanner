using AgilePlanner.DataAccess.PlannerContext.Entities;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// A reusable set of test steps in the project's library: a named group of one or more steps
/// (a common workflow, e.g. "Log in as admin") that can be inserted into any test plan. Test
/// plans insert a COPY of the set's steps, so later edits to the plan don't touch the library
/// (and vice versa).
/// </summary>
public class TestStepTemplate : AuditableEntity
{
    public long ProjectId { get; set; }
    public Project Project { get; set; } = default!;

    /// <summary>
    /// Per-project sequence number; displayed as "SET-{Number}".
    /// </summary>
    public int Number { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// The steps as JSON (same shape the plan editor uses:
    /// [{"description":"...","expectedResult":"...","notes":"...","imageDataUrl":"..."}, ...]);
    /// opaque to the server.
    /// </summary>
    public string StepsJson { get; set; } = "[]";
}
