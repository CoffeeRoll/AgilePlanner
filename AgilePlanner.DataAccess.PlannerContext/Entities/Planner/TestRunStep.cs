namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// One step's result within a test run. Description/expected/image are copied from the plan
/// step at run start - a snapshot, so the run remains an accurate record even after the plan
/// is edited or steps are removed.
/// </summary>
public class TestRunStep
{
    public long Id { get; set; }

    public long TestRunId { get; set; }
    public TestRun TestRun { get; set; } = default!;

    /// <summary>
    /// Order within the run (0-based, dense).
    /// </summary>
    public int Position { get; set; }

    // ---- snapshot of the plan step as executed ----
    public string Description { get; set; } = string.Empty;
    public string ExpectedResult { get; set; } = string.Empty;
    public string? ImageDataUrl { get; set; }

    /// <summary>
    /// Outcome: "pending", "passed", "failed", "partial", "skipped". Freeform so
    /// "or otherwise" states can be added without a migration.
    /// </summary>
    public string Status { get; set; } = "pending";

    /// <summary>
    /// Tester's observations for this step (actual result, defect refs, ...).
    /// </summary>
    public string? Notes { get; set; }
}
