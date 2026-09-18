namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// One entry of a test plan's procedure. Steps are value objects of their plan: the editor
/// saves the whole ordered list and the server reconciles (no soft delete, no audit trail -
/// runs snapshot the steps they executed, so history lives on TestRunStep). An entry is
/// either an INLINE step (its own content) or a REFERENCE to a reusable set (see
/// <see cref="TestStepTemplateId"/>) whose steps are pulled live, so edits to the set apply
/// to every plan that references it.
/// </summary>
public class TestPlanStep
{
    public long Id { get; set; }

    public long TestPlanId { get; set; }
    public TestPlan TestPlan { get; set; } = default!;

    /// <summary>
    /// Order within the plan (0-based, dense).
    /// </summary>
    public int Position { get; set; }

    /// <summary>
    /// When set, this entry REFERENCES a reusable step set instead of holding its own
    /// content - the set's current steps are expanded in place (read-only in the plan, and
    /// snapshotted into runs). The content fields below are unused for a reference.
    /// </summary>
    public long? TestStepTemplateId { get; set; }

    /// <summary>
    /// What to do.
    /// </summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// What should happen.
    /// </summary>
    public string ExpectedResult { get; set; } = string.Empty;

    public string? Notes { get; set; }

    /// <summary>
    /// Optional illustration, stored as a resized JPEG data URL (same pattern as
    /// profile images - no external file storage in the stack).
    /// </summary>
    public string? ImageDataUrl { get; set; }
}
