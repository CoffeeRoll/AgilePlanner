using System;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>A participant's estimate in a poker session's current round. One vote per user
/// per session; values are hidden from other members until the facilitator reveals. Values
/// are strings so the non-numeric cards fit the same slot: "0".."21", "coffee" (needs more
/// discussion), "?" (not enough information).</summary>
public class PokerVote
{
    public long Id { get; set; }
    public long PokerSessionId { get; set; }
    public PokerSession PokerSession { get; set; } = default!;
    public Guid UserId { get; set; }
    public string Value { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; }
}
