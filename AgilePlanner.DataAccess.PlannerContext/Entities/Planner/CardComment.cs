using AgilePlanner.DataAccess.PlannerContext.Entities;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// A comment left by a user on a card.
/// </summary>
public class CardComment : AuditableEntity
{
    public long CardId { get; set; }
    public string Body { get; set; } = string.Empty;
}
