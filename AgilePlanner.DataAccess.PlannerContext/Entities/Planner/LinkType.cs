namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// A configurable card-link relation, defined at the application level. Built-in types
/// (IsBuiltIn true) cannot be deleted; custom types are available to every project.
/// </summary>
public class LinkType
{
    public long Id { get; set; }

    /// <summary>
    /// Reading source -> target, e.g. "Blocks".
    /// </summary>
    public string ForwardLabel { get; set; } = string.Empty;

    /// <summary>
    /// Reading target -> source, e.g. "Is blocked by". Equal to ForwardLabel for
    /// symmetric relations ("Relates to").
    /// </summary>
    public string ReverseLabel { get; set; } = string.Empty;

    public bool IsBuiltIn { get; set; }

    /// <summary>
    /// Whether "source {ForwardLabel} target" means the source has to finish before the target
    /// can start. Links of such a type are checked against the plan on the dependency graph. A
    /// symmetric type (ForwardLabel equal to ReverseLabel) has no direction and never sets one.
    /// </summary>
    public bool SetsOrder { get; set; }
}
