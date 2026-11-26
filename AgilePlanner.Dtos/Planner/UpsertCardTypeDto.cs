using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// Create/edit payload for a card type: a project's custom type, or a built-in edited by a
    /// system admin. A member left null is left as it is on edit, and takes the default its kind or
    /// level gives on create (Specs/CardHierarchy.md, "Types").
    /// </summary>
    public class UpsertCardTypeDto
    {
        public required string Name { get; set; }

        /// <summary>
        /// Chip color as a hex string (e.g. "#5C6BC0").
        /// </summary>
        public string? Color { get; set; }

        /// <summary>
        /// "WorkItem" | "Container" | "Marker" - on create, when <see cref="LevelId"/> is not given,
        /// the level it implies: work, the lowest level above work, or none.
        /// </summary>
        public string? Kind { get; set; }

        /// <summary>
        /// The level the type sits on. Changing it is refused while it would move cards on or off
        /// boards, or put an existing card's parent below it.
        /// </summary>
        public long? LevelId { get; set; }

        /// <summary>
        /// Whether a card of the type must have its checklist done before it closes.
        /// </summary>
        public bool? ChecklistBlocksClose { get; set; }

        /// <summary>
        /// "Project" | "Program" | "Both": where a card of the type can be created.
        /// </summary>
        public string? Scope { get; set; }

        /// <summary>
        /// A container that can be planned into a sprint.
        /// </summary>
        public bool? Plannable { get; set; }

        /// <summary>
        /// A container that closes when all its children close.
        /// </summary>
        public bool? RollUpCompletion { get; set; }

        /// <summary>
        /// A container whose children's dates must fall inside its own.
        /// </summary>
        public bool? ChildrenWithinDates { get; set; }

        /// <summary>
        /// The types a container may hold; empty for any lower level. Forward-only: what it already
        /// holds is kept.
        /// </summary>
        public List<long>? AllowedChildTypeIds { get; set; }

        /// <summary>
        /// Whether the type can no longer be chosen for a new card.
        /// </summary>
        public bool? IsRetired { get; set; }
    }
}
