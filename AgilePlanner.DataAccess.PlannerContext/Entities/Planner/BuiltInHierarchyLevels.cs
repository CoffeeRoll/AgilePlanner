using System.Collections.Generic;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// The levels a new database is seeded with, in code: what the migration inserts, and what a
/// database without the seed rows (a test's in-memory one) reads instead.
/// </summary>
/// <remarks>
/// Once seeded these are ordinary rows a system admin can rename, and nothing in the application
/// asks for one of them by name. Only <see cref="HierarchyLevel.WorkId"/> is fixed.
/// </remarks>
public static class BuiltInHierarchyLevels
{
    public const long FeatureId = 2;
    public const long EpicId = 3;
    public const long ProgramEpicId = 4;

    public static readonly IReadOnlyList<HierarchyLevel> All =
    [
        new()
        {
            Id = HierarchyLevel.WorkId, Name = "Work", NameKey = "cards.levels.work",
            PluralName = "Work", PluralNameKey = "cards.levelPlurals.work", Rank = 0,
        },
        new()
        {
            Id = FeatureId, Name = "Feature", NameKey = "cards.levels.feature",
            PluralName = "Features", PluralNameKey = "cards.levelPlurals.feature", Rank = 1,
        },
        new()
        {
            Id = EpicId, Name = "Epic", NameKey = "cards.levels.epic",
            PluralName = "Epics", PluralNameKey = "cards.levelPlurals.epic", Rank = 2,
        },
        new()
        {
            Id = ProgramEpicId, Name = "Program Epic", NameKey = "cards.levels.programEpic",
            PluralName = "Program Epics", PluralNameKey = "cards.levelPlurals.programEpic", Rank = 3,
        },
    ];
}
