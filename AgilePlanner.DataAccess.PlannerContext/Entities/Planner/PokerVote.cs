using System;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>A member's planning-poker estimate for a card. One vote per user per card;
/// values are hidden from other members until the card's votes are revealed.</summary>
public class PokerVote
{
    public long Id { get; set; }
    public long CardId { get; set; }
    public Guid UserId { get; set; }
    public int Points { get; set; }
    public DateTime UpdatedAt { get; set; }
}
