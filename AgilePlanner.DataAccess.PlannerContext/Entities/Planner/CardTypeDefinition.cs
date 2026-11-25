using System;
using System.Collections.Generic;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// A card type as a persisted row: the source of truth that <see cref="Card.CardTypeId"/> points
/// at. The built-ins are seeded with fixed ids (<see cref="BuiltInCardTypes"/>; the original eight
/// equal their <see cref="CardType"/> enum value) and <see cref="IsBuiltIn"/> set; project admins
/// add custom types, with <see cref="ProjectId"/> set, inherited down the program chain.
/// </summary>
/// <remarks>
/// What a type does follows from its <see cref="LevelId"/> and the settings below, never from
/// which type it is. Whether it is work, a container or a marker is derived, not stored
/// (<see cref="CardTypeInfo"/>), so the row cannot disagree with itself. See Specs/CardHierarchy.md.
/// </remarks>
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
    /// The translation key a seeded type is shown by, until someone renames it. Null for a
    /// custom type, and once renamed.
    /// </summary>
    public string? NameKey { get; set; }

    /// <summary>
    /// Chip color as a hex string (e.g. "#5C6BC0").
    /// </summary>
    public string Color { get; set; } = "#757575";

    public bool IsBuiltIn { get; set; }

    /// <summary>
    /// Position among a project's types in the picker.
    /// </summary>
    public int SortOrder { get; set; }

    /// <summary>
    /// The level the type sits on (<see cref="HierarchyLevel"/>). Null for a marker, which sits
    /// on none: it holds nothing and counts as nothing.
    /// </summary>
    public long? LevelId { get; set; }

    /// <summary>
    /// A single date on the timeline, never on the backlog or board, holding nothing.
    /// </summary>
    public bool TimelineMarker { get; set; }

    /// <summary>
    /// Where a card of the type can be created.
    /// </summary>
    public CardTypeScope Scope { get; set; }

    /// <summary>
    /// A container that can be planned into a sprint, which commits the work under it.
    /// </summary>
    public bool Plannable { get; set; }

    /// <summary>
    /// Closes when all its children are closed, and reopens when one of them opens.
    /// </summary>
    public bool RollUpCompletion { get; set; }

    /// <summary>
    /// Its children's dates default from its own and must fall inside them, and its own cannot
    /// move to strand them.
    /// </summary>
    public bool ChildrenWithinDates { get; set; }

    /// <summary>
    /// A card of this type cannot be closed while any line of its checklist is open.
    /// </summary>
    public bool ChecklistBlocksClose { get; set; }

    /// <summary>
    /// Cannot be chosen for a new card. Cards that already have the type keep it.
    /// </summary>
    public bool IsRetired { get; set; }

    /// <summary>
    /// The capability record used across the app, built from this row, the level it sits on and
    /// the types it may hold.
    /// </summary>
    public CardTypeInfo ToInfo(HierarchyLevel? level, IReadOnlyList<long> allowedChildTypeIds) => new()
    {
        Id = Id,
        // A seeded row of the original eight still names its enum value, for the code that asks
        // for one of them; any other type never does.
        Type = IsBuiltIn && Enum.IsDefined(typeof(CardType), (int)Id) ? (CardType)Id : null,
        ProjectId = ProjectId,
        Name = Name,
        NameKey = NameKey,
        Color = Color,
        LevelId = level?.Id,
        LevelRank = level?.Rank,
        LevelName = level?.Name,
        LevelNameKey = level?.NameKey,
        TimelineMarker = TimelineMarker,
        Scope = Scope,
        Plannable = Plannable,
        RollUpCompletion = RollUpCompletion,
        ChildrenWithinDates = ChildrenWithinDates,
        ChecklistBlocksClose = ChecklistBlocksClose,
        IsRetired = IsRetired,
        IsBuiltIn = IsBuiltIn,
        SortOrder = SortOrder,
        AllowedChildTypeIds = allowedChildTypeIds,
    };
}
