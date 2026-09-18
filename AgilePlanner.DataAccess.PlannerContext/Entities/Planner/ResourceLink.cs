using System;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// A directed, labeled edge in the reference graph. Reads as
/// "source {Relation} target" (e.g. card "references" pull request, requirement
/// "is documented by" wiki page). Relations are freeform strings so plugins can
/// introduce their own without schema changes.
/// </summary>
public class ResourceLink
{
    public long Id { get; set; }
    public long SourceRefId { get; set; }
    public long TargetRefId { get; set; }

    /// <summary>
    /// Edge label; defaults to "references".
    /// </summary>
    public string Relation { get; set; } = "references";

    public DateTime CreatedAt { get; set; }
    public string CreatedByName { get; set; } = string.Empty;
}
