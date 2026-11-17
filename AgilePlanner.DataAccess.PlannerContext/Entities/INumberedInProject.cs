namespace AgilePlanner.DataAccess.PlannerContext.Entities;

/// <summary>
/// A row that takes the next number in its project's own sequence, which people then use to name
/// it: a card (AGP-42), a requirement (REQ-7), a test plan, a test run, a step set.
/// </summary>
/// <remarks>
/// The number is unique within the project, by an index on each table. It is given when the row
/// is saved, never chosen by the caller, because two rows created in the same moment would
/// otherwise choose the same one.
/// </remarks>
public interface INumberedInProject
{
    long ProjectId { get; }

    int Number { get; set; }
}
