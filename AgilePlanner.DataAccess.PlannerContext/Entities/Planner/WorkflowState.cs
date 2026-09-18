namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// One state in a project's workflow for a given card type. Every workflow is bracketed by
/// the fixed built-ins "New" (start) and "Closed" (complete) which cannot be renamed or
/// deleted; admins manage the intermediate states. Cards store the state NAME, so deleting
/// a state never corrupts cards - they simply become orphans on the board until moved.
/// </summary>
public class WorkflowState
{
    /// <summary>
    /// Every card starts here.
    /// </summary>
    public const string NewName = "New";

    /// <summary>
    /// A card is complete exactly when it is in this state.
    /// </summary>
    public const string ClosedName = "Closed";

    /// <summary>
    /// Position value for "Closed" so it always sorts last.
    /// </summary>
    public const int ClosedPosition = 1_000_000;

    public long Id { get; set; }
    public long ProjectId { get; set; }

    /// <summary>
    /// Workflows are configured per card type - the type's id (a built-in's enum value or
    /// a custom type's row id, matching <see cref="Card.CardTypeId"/>).
    /// </summary>
    public long CardTypeId { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Order within the workflow: "New" = 0, intermediates 1..n, "Closed" = last.
    /// </summary>
    public int Position { get; set; }

    /// <summary>
    /// True for the built-in "New"/"Closed" states - undeletable and uneditable.
    /// </summary>
    public bool IsFixed { get; set; }
}
