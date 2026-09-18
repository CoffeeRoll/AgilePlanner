using System;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// A directed association between two cards in the same project.
/// </summary>
public class CardLink
{
    public long Id { get; set; }
    public long SourceCardId { get; set; }
    public long TargetCardId { get; set; }

    /// <summary>
    /// The relation kind (see <see cref="LinkType"/>). Reads as
    /// "source {ForwardLabel} target" / "target {ReverseLabel} source".
    /// </summary>
    public long LinkTypeId { get; set; }

    public DateTime CreatedAt { get; set; }
}
