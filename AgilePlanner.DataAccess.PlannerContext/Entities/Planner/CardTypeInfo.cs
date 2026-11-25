using System.Collections.Generic;
using System.Linq;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// The broad role a card type plays, used to seed sensible capability defaults and to group
/// types in the UI. The individual capability flags on <see cref="CardTypeInfo"/> are the
/// source of truth for behavior; the kind is a convenience.
/// </summary>
public enum CardTypeKind
{
    /// <summary>
    /// Real work: schedulable onto sprints/boards (Task, Bug, Story, Feature).
    /// </summary>
    WorkItem = 0,

    /// <summary>
    /// A bucket that groups other cards and isn't itself scheduled (Epic, ProgramEpic).
    /// </summary>
    Container = 1,

    /// <summary>
    /// A single-date marker that lives on the timeline only (Milestone).
    /// </summary>
    Marker = 2,
}

/// <summary>
/// The behavior of a card type, as data. Today these describe the built-in <see cref="CardType"/>
/// values (see <see cref="BuiltInCardTypes"/>); when custom types land they'll be rows carrying
/// the same fields. Behavior across the app is meant to be gated by these capabilities rather
/// than by checking specific types (e.g. "schedulable" instead of "not Epic and not Milestone").
/// </summary>
public sealed class CardTypeInfo
{
    /// <summary>
    /// Stable identity, matching <see cref="CardTypeDefinition.Id"/> and
    /// <see cref="Card.CardTypeId"/>. Built-ins use their <see cref="CardType"/> enum value
    /// (0..7); custom types use their row id.
    /// </summary>
    public long Id { get; init; }

    /// <summary>
    /// The built-in enum value this describes, or null for a custom type. Used by the
    /// program/epic logic that is specific to a particular built-in (e.g. "is this a Milestone").
    /// A custom type is never one of those, so its <c>null</c> falls through those checks.
    /// </summary>
    public CardType? Type { get; init; }

    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// The type's color as a hex string, and the one source of it. Sent with every card
    /// as TypeColor, and the color any card of the type shows when it has none of its own: its
    /// chip, its timeline bar or marker, the tag on cards under an epic. The web client keeps no
    /// palette of its own, so a type looks the same on every page.
    /// </summary>
    public string Color { get; init; } = "#757575";

    public CardTypeKind Kind { get; init; }

    /// <summary>
    /// Eligible for the backlog, sprints and the board. False for containers/markers.
    /// </summary>
    public bool Schedulable { get; init; }

    /// <summary>
    /// Single-date, timeline-only; never appears on the backlog or board.
    /// </summary>
    public bool TimelineMarker { get; init; }

    /// <summary>
    /// May hold child cards (epic membership, or a task's subtasks).
    /// </summary>
    public bool CanContainChildren { get; init; }

    /// <summary>
    /// Completion is derived from its children (all children closed -> closed).
    /// </summary>
    public bool RollUpCompletion { get; init; }

    /// <summary>
    /// Nesting rank: a type may parent types of a strictly lower level. Null for markers,
    /// which never participate in the parent/child hierarchy.
    /// </summary>
    public int? Level { get; init; }

    /// <summary>
    /// True for the code-defined built-ins; false for project-defined custom types.
    /// </summary>
    public bool IsBuiltIn { get; init; } = true;

    /// <summary>
    /// A card of this type cannot be closed while any line of its checklist is open. Off for
    /// every built-in; a project turns it on for the types that need it.
    /// </summary>
    public bool ChecklistBlocksClose { get; init; }
}

/// <summary>
/// The built-in card types, in code, as the single source of truth for their capabilities.
/// Built-ins are immutable, so they don't need a table yet - the custom-type step introduces
/// persistence and folds these in as seeded rows. Keep this in sync with Specs/CardTypes.md.
/// </summary>
public static class BuiltInCardTypes
{
    public static readonly IReadOnlyList<CardTypeInfo> All = new[]
    {
        new CardTypeInfo
        {
            Id = (long)CardType.Task, Type = CardType.Task, Name = "Task", Color = "#5C6BC0", Kind = CardTypeKind.WorkItem,
            Schedulable = true, CanContainChildren = true, Level = 10,
        },
        new CardTypeInfo
        {
            Id = (long)CardType.Bug, Type = CardType.Bug, Name = "Bug", Color = "#C62828", Kind = CardTypeKind.WorkItem,
            Schedulable = true, Level = 10,
        },
        new CardTypeInfo
        {
            Id = (long)CardType.Story, Type = CardType.Story, Name = "Story", Color = "#2E7D32", Kind = CardTypeKind.WorkItem,
            Schedulable = true, Level = 10,
        },
        new CardTypeInfo
        {
            Id = (long)CardType.Feature, Type = CardType.Feature, Name = "Feature", Color = "#0288D1", Kind = CardTypeKind.WorkItem,
            Schedulable = true, Level = 10,
        },
        new CardTypeInfo
        {
            Id = (long)CardType.Epic, Type = CardType.Epic, Name = "Epic", Color = "#7E57C2", Kind = CardTypeKind.Container,
            CanContainChildren = true, RollUpCompletion = true, Level = 20,
        },
        new CardTypeInfo
        {
            Id = (long)CardType.ProgramEpic, Type = CardType.ProgramEpic, Name = "Program Epic", Color = "#5E35B1", Kind = CardTypeKind.Container,
            CanContainChildren = true, RollUpCompletion = true, Level = 30,
        },
        new CardTypeInfo
        {
            Id = (long)CardType.Milestone, Type = CardType.Milestone, Name = "Milestone", Color = "#00897B", Kind = CardTypeKind.Marker,
            TimelineMarker = true, Level = null,
        },
        new CardTypeInfo
        {
            // Managed under its parent task, so not schedulable (off the backlog/board) and
            // can't nest further. Sits below Task in the hierarchy.
            Id = (long)CardType.Subtask, Type = CardType.Subtask, Name = "Subtask", Color = "#78909C", Kind = CardTypeKind.WorkItem,
            Schedulable = false, CanContainChildren = false, Level = 5,
        },
    };

    private static readonly Dictionary<CardType, CardTypeInfo> ByType = All.ToDictionary(t => t.Type!.Value);

    /// <summary>
    /// Built-ins keyed by their stable <see cref="CardTypeInfo.Id"/> (== the enum value),
    /// for resolving a card's <see cref="Card.CardTypeId"/> without a DB hit.
    /// </summary>
    public static readonly IReadOnlyDictionary<long, CardTypeInfo> ById = All.ToDictionary(t => t.Id);

    /// <summary>
    /// The definition for a built-in type. Falls back to Task for any unexpected value
    /// so callers never have to null-check a known enum.
    /// </summary>
    public static CardTypeInfo For(CardType type) =>
        ByType.TryGetValue(type, out var info) ? info : ByType[CardType.Task];

    /// <summary>
    /// The built-in definition for an id, or null when the id isn't a built-in (i.e. it's
    /// a custom type that must be resolved from the database).
    /// </summary>
    public static CardTypeInfo? For(long id) => ById.GetValueOrDefault(id);

    /// <summary>
    /// True when the id belongs to a code-defined built-in (0..7).
    /// </summary>
    public static bool IsBuiltInId(long id) => ById.ContainsKey(id);

    /// <summary>
    /// The schedulable types (backlog/sprint/board eligible), as an array so it
    /// translates to a SQL <c>IN</c> in EF queries.
    /// </summary>
    public static readonly CardType[] SchedulableTypes =
        All.Where(t => t.Schedulable).Select(t => t.Type!.Value).ToArray();
}
