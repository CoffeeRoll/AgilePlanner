namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// One type a container type may hold. A container type with no rows here may hold any type on
/// a lower level; one with rows holds only those. See Specs/CardHierarchy.md, "Types".
/// </summary>
public class CardTypeAllowedChild
{
    public long ParentTypeId { get; set; }

    public long ChildTypeId { get; set; }
}
