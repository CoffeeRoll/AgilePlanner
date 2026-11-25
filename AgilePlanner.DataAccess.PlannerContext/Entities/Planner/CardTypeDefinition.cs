namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// A card type as a persisted row: the source of truth that <see cref="Card.CardTypeId"/> points
/// at. The eight built-ins are seeded with fixed ids equal to their <see cref="CardType"/> enum
/// value (0..7, <see cref="IsBuiltIn"/> true, undeletable - the <c>LinkType</c> precedent);
/// project admins add custom types (their <see cref="ProjectId"/> set, inherited down the program
/// chain). Behavior is driven by the capability flags, mirroring <see cref="CardTypeInfo"/> - keep
/// the seeded built-in rows in sync with <see cref="BuiltInCardTypes"/>.
/// </summary>
public class CardTypeDefinition
{
    public long Id { get; set; }

    /// <summary>
    /// Null for a built-in/global type; set to the owning project for a custom type,
    /// which is then available to that project and everything under it in the program chain.
    /// </summary>
    public long? ProjectId { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Chip color as a hex string (e.g. "#5C6BC0").
    /// </summary>
    public string Color { get; set; } = "#757575";

    /// <summary>
    /// The broad role, which presets the capability flags below when a type is created.
    /// </summary>
    public CardTypeKind Kind { get; set; }

    public bool IsBuiltIn { get; set; }

    /// <summary>
    /// Position among a project's types in the picker.
    /// </summary>
    public int SortOrder { get; set; }

    // ---- capabilities (mirror CardTypeInfo) ----
    public bool Schedulable { get; set; }
    public bool TimelineMarker { get; set; }
    public bool CanContainChildren { get; set; }
    public bool RollUpCompletion { get; set; }
    public int? Level { get; set; }

    /// <summary>
    /// A card of this type cannot be closed while any line of its checklist is open.
    /// </summary>
    public bool ChecklistBlocksClose { get; set; }

    /// <summary>
    /// The capability record used across the app, built from this row.
    /// </summary>
    public CardTypeInfo ToInfo() => new()
    {
        Id = Id,
        Type = null, // a custom type is never a built-in enum value
        Name = Name,
        Color = Color,
        Kind = Kind,
        Schedulable = Schedulable,
        TimelineMarker = TimelineMarker,
        CanContainChildren = CanContainChildren,
        RollUpCompletion = RollUpCompletion,
        Level = Level,
        IsBuiltIn = IsBuiltIn,
        ChecklistBlocksClose = ChecklistBlocksClose,
    };

    /// <summary>
    /// The sensible capability defaults for a base kind (D4): work items schedule and
    /// sit at the task level, containers group and roll up, markers live on the timeline. Applied
    /// when a custom type is created so an admin only picks a kind, name and color.
    /// </summary>
    public static (bool Schedulable, bool TimelineMarker, bool CanContainChildren, bool RollUpCompletion, int? Level)
        Defaults(CardTypeKind kind) => kind switch
        {
            CardTypeKind.Container => (false, false, true, true, 20),
            CardTypeKind.Marker => (false, true, false, false, null),
            _ => (true, false, false, false, 10), // WorkItem
        };
}
