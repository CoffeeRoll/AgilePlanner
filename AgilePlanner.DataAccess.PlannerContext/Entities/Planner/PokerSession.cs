using AgilePlanner.DataAccess.PlannerContext.Entities;
using System;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// A planning-poker room. Each project member gets at most one room (keyed by facilitator),
/// created on demand; others join it and vote on the task the facilitator selects. Only the
/// facilitator may pick the task, reveal the votes, and apply points. Ending a room hard-
/// deletes it and its votes, so there is no closed/ended state to track.
/// </summary>
public class PokerSession : AuditableEntity
{
    public long ProjectId { get; set; }
    public Project Project { get; set; } = default!;

    /// <summary>The initiator; the only user allowed to steer the room. Unique per project
    /// (one room per user), so the "create room" action is idempotent.</summary>
    public Guid FacilitatorUserId { get; set; }

    /// <summary>The task currently being pointed (null until the facilitator picks one).</summary>
    public long? CurrentCardId { get; set; }

    /// <summary>Whether the current round's votes are face-up.</summary>
    public bool Revealed { get; set; }
}
