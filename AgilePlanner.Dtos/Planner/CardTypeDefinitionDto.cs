using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// A card type and what it does, as served to the client: the built-ins and the project's
    /// custom types. Behavior on the client should be gated by these, not by checking specific
    /// type values. See Specs/CardHierarchy.md.
    /// </summary>
    public class CardTypeDefinitionDto
    {
        /// <summary>
        /// The card's numeric type (matches CardDto.Type). For built-ins this is the
        /// enum value; custom types will carry their own identity.
        /// </summary>
        public int Type { get; set; }

        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// The translation key a seeded type is shown by until it is renamed; null otherwise.
        /// </summary>
        public string? NameKey { get; set; }

        /// <summary>
        /// Chip color (hex).
        /// </summary>
        public string Color { get; set; } = string.Empty;

        /// <summary>
        /// "WorkItem" | "Container" | "Marker".
        /// </summary>
        public string Kind { get; set; } = string.Empty;

        public bool IsBuiltIn { get; set; }

        // ---- capabilities ----
        // Kind, Schedulable, CanContainChildren and Level follow from the level the type sits on.
        public bool Schedulable { get; set; }
        public bool TimelineMarker { get; set; }
        public bool CanContainChildren { get; set; }
        public bool RollUpCompletion { get; set; }

        /// <summary>
        /// The rank of the level the type sits on: 0 for work, higher for containers, which hold
        /// lower ranks. Null for a marker.
        /// </summary>
        public int? Level { get; set; }

        /// <summary>
        /// The level the type sits on, and its name. Null for a marker.
        /// </summary>
        public long? LevelId { get; set; }
        public string? LevelName { get; set; }
        public string? LevelNameKey { get; set; }

        /// <summary>
        /// Where a card of the type can be created: "Project" | "Program" | "Both".
        /// </summary>
        public string Scope { get; set; } = string.Empty;

        /// <summary>
        /// A container that can be planned into a sprint, committing the work under it.
        /// </summary>
        public bool Plannable { get; set; }

        /// <summary>
        /// Its children's dates default from its own and must fall inside them.
        /// </summary>
        public bool ChildrenWithinDates { get; set; }

        /// <summary>
        /// The types it may hold; empty for any type on a lower level.
        /// </summary>
        public List<long> AllowedChildTypeIds { get; set; } = new();

        /// <summary>
        /// Cannot be chosen for a new card. Cards that have it keep it, and show it.
        /// </summary>
        public bool IsRetired { get; set; }

        /// <summary>
        /// Hidden from this project's pickers by the project or one above it. Cards that have it
        /// keep it.
        /// </summary>
        public bool IsHidden { get; set; }

        /// <summary>
        /// Hidden by this project itself, so this project can show it again; one hidden higher up
        /// is shown again there.
        /// </summary>
        public bool HiddenHere { get; set; }

        /// <summary>
        /// The project that defined a custom type; null for a built-in.
        /// </summary>
        public long? ProjectId { get; set; }

        /// <summary>
        /// A card of this type cannot be closed while any line of its checklist is open.
        /// </summary>
        public bool ChecklistBlocksClose { get; set; }
    }
}
