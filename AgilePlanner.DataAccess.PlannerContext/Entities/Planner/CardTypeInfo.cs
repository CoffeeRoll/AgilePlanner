using System.Collections.Generic;
using System.Linq;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// The broad role a card type plays: work, a container of other cards, or a marker. Derived from
/// the type's level (<see cref="CardTypeInfo.Kind"/>), never stored, and used to group types in the
/// UI and to answer "is this work".
/// </summary>
public enum CardTypeKind
{
    /// <summary>
    /// Real work, on the work level: it goes on boards and into sprints.
    /// </summary>
    WorkItem = 0,

    /// <summary>
    /// On a level above work: it holds cards of lower levels and is not itself scheduled.
    /// </summary>
    Container = 1,

    /// <summary>
    /// On no level: a single date on the timeline only.
    /// </summary>
    Marker = 2,
}

/// <summary>
/// What a card type does, as data: the record every part of the app asks instead of asking which
/// type a card is. Built from a <see cref="CardTypeDefinition"/> row and the level it sits on.
/// </summary>
public sealed class CardTypeInfo
{
    /// <summary>
    /// Stable identity, matching <see cref="CardTypeDefinition.Id"/> and
    /// <see cref="Card.CardTypeId"/>.
    /// </summary>
    public long Id { get; init; }

    /// <summary>
    /// The enum value of one of the original eight built-ins, or null for any other type. Only the
    /// remaining code that asks for a particular built-in reads it; a custom type falls through
    /// those checks.
    /// </summary>
    public CardType? Type { get; init; }

    /// <summary>
    /// The project that defined a custom type, or null for a built-in.
    /// </summary>
    public long? ProjectId { get; init; }

    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// The translation key a seeded type is shown by until renamed; null otherwise.
    /// </summary>
    public string? NameKey { get; init; }

    /// <summary>
    /// The type's color as a hex string, and the one source of it. Sent with every card
    /// as TypeColor, and the color any card of the type shows when it has none of its own: its
    /// chip, its timeline bar or marker, the tag on cards under an epic. The web client keeps no
    /// palette of its own, so a type looks the same on every page.
    /// </summary>
    public string Color { get; init; } = "#757575";

    /// <summary>
    /// The level the type sits on, or null for a marker.
    /// </summary>
    public long? LevelId { get; init; }

    /// <summary>
    /// That level's rank: 0 is work, and higher holds lower. Null for a marker.
    /// </summary>
    public int? LevelRank { get; init; }

    public string? LevelName { get; init; }

    public string? LevelNameKey { get; init; }

    /// <summary>
    /// Single-date, timeline-only; never appears on the backlog or board.
    /// </summary>
    public bool TimelineMarker { get; init; }

    public CardTypeScope Scope { get; init; }

    /// <summary>
    /// A container that can be planned into a sprint, committing the work under it.
    /// </summary>
    public bool Plannable { get; init; }

    /// <summary>
    /// Completion is derived from its children (all children closed -> closed).
    /// </summary>
    public bool RollUpCompletion { get; init; }

    /// <summary>
    /// Its children's dates default from its own and must fall inside them.
    /// </summary>
    public bool ChildrenWithinDates { get; init; }

    /// <summary>
    /// A card of this type cannot be closed while any line of its checklist is open.
    /// </summary>
    public bool ChecklistBlocksClose { get; init; }

    /// <summary>
    /// Cannot be chosen for a new card; cards that have it keep it.
    /// </summary>
    public bool IsRetired { get; init; }

    /// <summary>
    /// True for the seeded types; false for project-defined custom types.
    /// </summary>
    public bool IsBuiltIn { get; init; } = true;

    /// <summary>
    /// Position among the types in a picker.
    /// </summary>
    public int SortOrder { get; init; }

    /// <summary>
    /// The types this one may hold. Empty means any type on a lower level.
    /// </summary>
    public IReadOnlyList<long> AllowedChildTypeIds { get; init; } = [];

    // ---- derived from the level, never stored ----

    /// <summary>
    /// Work on the work level, a container above it, a marker on none.
    /// </summary>
    public CardTypeKind Kind =>
        TimelineMarker || LevelRank is null ? CardTypeKind.Marker
        : LevelRank == 0 ? CardTypeKind.WorkItem
        : CardTypeKind.Container;

    /// <summary>
    /// Eligible for the backlog, sprints and the board: work.
    /// </summary>
    public bool Schedulable => Kind == CardTypeKind.WorkItem;

    /// <summary>
    /// May hold child cards: a container. Work holds a checklist, not cards.
    /// </summary>
    public bool CanContainChildren => Kind == CardTypeKind.Container;

    /// <summary>
    /// The level's rank, under the name the wire has always used for "a type may parent types of
    /// a strictly lower level". Null for a marker.
    /// </summary>
    public int? Level => Kind == CardTypeKind.Marker ? null : LevelRank;
}

/// <summary>
/// The types a new database is seeded with, in code: what the migrations insert, and what a
/// database without the seed rows (a test's in-memory one) reads instead.
/// </summary>
/// <remarks>
/// Once seeded these are ordinary rows. What each does comes from its level and settings, and a
/// system admin may change those; nothing here is consulted for a type whose row exists.
/// </remarks>
public static class BuiltInCardTypes
{
    /// <summary>
    /// The Feature container: the level above work. Not one of the original eight, so it has no
    /// enum value; the work-item Feature it replaces (id 4) is retired.
    /// </summary>
    public const long FeatureContainerId = 8;

    /// <summary>
    /// The built-ins as the rows the migrations seed.
    /// </summary>
    public static readonly IReadOnlyList<CardTypeDefinition> Rows =
    [
        Row(CardType.Task, "Task", "cards.types.task", "#5C6BC0", HierarchyLevel.WorkId, sortOrder: 0),
        Row(CardType.Bug, "Bug", "cards.types.bug", "#C62828", HierarchyLevel.WorkId, sortOrder: 1),
        Row(CardType.Story, "Story", "cards.types.story", "#2E7D32", HierarchyLevel.WorkId, sortOrder: 2),
        new()
        {
            Id = FeatureContainerId, Name = "Feature", NameKey = "cards.types.feature", Color = "#F57C00",
            IsBuiltIn = true, LevelId = BuiltInHierarchyLevels.FeatureId, Scope = CardTypeScope.Project,
            Plannable = true, RollUpCompletion = true, SortOrder = 3,
        },
        Row(CardType.Epic, "Epic", "cards.types.epic", "#7E57C2", BuiltInHierarchyLevels.EpicId, sortOrder: 4,
            rollUp: true),
        Row(CardType.ProgramEpic, "Program Epic", "cards.types.programEpic", "#5E35B1",
            BuiltInHierarchyLevels.ProgramEpicId, sortOrder: 5, rollUp: true, scope: CardTypeScope.Program,
            childrenWithinDates: true),
        Row(CardType.Milestone, "Milestone", "cards.types.milestone", "#00897B", levelId: null, sortOrder: 6,
            marker: true, scope: CardTypeScope.Both),
        // Retired: a work item named like a container, replaced by the Feature container above.
        // Its cards keep it, with their sprints, boards and history.
        Row(CardType.Feature, "Feature (work item)", "cards.types.featureWorkItem", "#0288D1", HierarchyLevel.WorkId,
            sortOrder: 7, retired: true),
        // Retired: subtasks became checklist lines. Archived subtask cards keep the type.
        Row(CardType.Subtask, "Subtask", "cards.types.subtask", "#78909C", HierarchyLevel.WorkId, sortOrder: 8,
            retired: true),
    ];

    /// <summary>
    /// What each built-in container may hold, as seeded. A container not listed may hold any
    /// lower level.
    /// </summary>
    public static readonly IReadOnlyList<CardTypeAllowedChild> AllowedChildren =
    [
        new() { ParentTypeId = (long)CardType.ProgramEpic, ChildTypeId = (long)CardType.Epic },
        new() { ParentTypeId = (long)CardType.ProgramEpic, ChildTypeId = (long)CardType.ProgramEpic },
    ];

    /// <summary>
    /// The built-ins as capability records, built from <see cref="Rows"/> and
    /// <see cref="BuiltInHierarchyLevels"/>.
    /// </summary>
    public static readonly IReadOnlyList<CardTypeInfo> All = Rows
        .Select(r => r.ToInfo(
            BuiltInHierarchyLevels.All.FirstOrDefault(l => l.Id == r.LevelId),
            AllowedChildren.Where(a => a.ParentTypeId == r.Id).Select(a => a.ChildTypeId).ToList()))
        .ToList();

    private static readonly Dictionary<CardType, CardTypeInfo> ByType = All
        .Where(t => t.Type is not null)
        .ToDictionary(t => t.Type!.Value);

    /// <summary>
    /// Built-ins keyed by their stable <see cref="CardTypeInfo.Id"/>.
    /// </summary>
    public static readonly IReadOnlyDictionary<long, CardTypeInfo> ById = All.ToDictionary(t => t.Id);

    /// <summary>
    /// The definition for one of the original eight. Falls back to Task for any unexpected value
    /// so callers never have to null-check a known enum.
    /// </summary>
    public static CardTypeInfo For(CardType type) =>
        ByType.TryGetValue(type, out var info) ? info : ByType[CardType.Task];

    /// <summary>
    /// The seeded definition for an id, or null when the id is not a built-in.
    /// </summary>
    public static CardTypeInfo? For(long id) => ById.GetValueOrDefault(id);

    /// <summary>
    /// True when the id belongs to a seeded built-in.
    /// </summary>
    public static bool IsBuiltInId(long id) => ById.ContainsKey(id);

    private static CardTypeDefinition Row(
        CardType type, string name, string nameKey, string color, long? levelId, int sortOrder,
        bool rollUp = false, bool marker = false, bool retired = false, bool childrenWithinDates = false,
        CardTypeScope scope = CardTypeScope.Project) => new()
        {
            Id = (long)type,
            Name = name,
            NameKey = nameKey,
            Color = color,
            IsBuiltIn = true,
            LevelId = levelId,
            TimelineMarker = marker,
            Scope = scope,
            RollUpCompletion = rollUp,
            ChildrenWithinDates = childrenWithinDates,
            IsRetired = retired,
            SortOrder = sortOrder,
        };
}
