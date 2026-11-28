namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// Where a card type can be created: in projects, in programs, or in both.
/// </summary>
/// <remarks>
/// A program is a planning layer over projects, so it holds only the types made for planning at
/// that height. Which those are is this setting on each type, not a list of types in code.
/// </remarks>
public enum CardTypeScope
{
    Project = 0,
    Program = 1,
    Both = 2,
}
