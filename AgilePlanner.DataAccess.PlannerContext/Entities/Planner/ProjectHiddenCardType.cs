namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// A card type a project keeps out of its pickers, and so out of the pickers of every project
/// under it. A team that uses Story and not Task hides Task; cards that have it keep it (Specs/
/// CardHierarchy.md, "Types that behave the same").
/// </summary>
public class ProjectHiddenCardType
{
    public long ProjectId { get; set; }

    public long CardTypeId { get; set; }
}
