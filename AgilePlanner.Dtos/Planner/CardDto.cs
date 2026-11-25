using System;
using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    public class CardDto
    {
        public long Id { get; set; }
        public long ProjectId { get; set; }
        public long? BoardId { get; set; }
        public long? ColumnId { get; set; }
        public long? SwimlaneId { get; set; }
        public long? SprintId { get; set; }

        /// <summary>
        /// Per-project sequence number; render with ProjectKey as "AGP-42".
        /// </summary>
        public int Number { get; set; }

        /// <summary>
        /// Short key of the owning project (enriched).
        /// </summary>
        public string ProjectKey { get; set; } = string.Empty;

        /// <summary>
        /// The parent (enriched) when it is in the same project: an older name for
        /// <see cref="ParentId"/>, from when only an epic could be a parent. Says nothing about
        /// the parent's type.
        /// </summary>
        public long? EpicId { get; set; }

        /// <summary>
        /// That parent's title (enriched).
        /// </summary>
        public string? EpicTitle { get; set; }

        /// <summary>
        /// That parent's color (enriched): its own, else its type's. Null only when there is no
        /// parent in the same project.
        /// </summary>
        public string? EpicColor { get; set; }

        /// <summary>
        /// The card's parent: the container it sits in, in this project or the program it sits
        /// under. See Specs/CardHierarchy.md, "One parent".
        /// </summary>
        public long? ParentId { get; set; }

        /// <summary>
        /// The parent's title (enriched).
        /// </summary>
        public string? ParentTitle { get; set; }

        /// <summary>
        /// The parent (enriched) when it is in the parent program: an older name for
        /// <see cref="ParentId"/>, from when only a Program Epic could be one there.
        /// </summary>
        public long? ProgramEpicId { get; set; }

        /// <summary>
        /// That parent's title (enriched).
        /// </summary>
        public string? ProgramEpicTitle { get; set; }

        /// <summary>
        /// The card's own display color (hex), which epics, program epics and milestones may set.
        /// Null means the type's color, TypeColor.
        /// </summary>
        public string? Color { get; set; }

        /// <summary>
        /// Free-form labels (normalized server-side).
        /// </summary>
        public List<string> Tags { get; set; } = new();

        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }

        /// <summary>
        /// The card's type id - a built-in's enum value (0=Task, 1=Bug, 2=Story, 3=Epic,
        /// 4=Feature, 5=ProgramEpic, 6=Milestone, 7=Subtask) or a custom type's row id. Compare to
        /// the built-in enum values for built-in-specific UI; render with TypeName/TypeColor.
        /// </summary>
        public int Type { get; set; }

        /// <summary>
        /// The type's display name (enriched) - "Task", "Spike", ... Renders the type chip
        /// so custom types show correctly, not their numeric id.
        /// </summary>
        public string TypeName { get; set; } = string.Empty;

        /// <summary>
        /// The translation key a seeded type is shown by until it is renamed (enriched); null
        /// otherwise, when TypeName is what to show.
        /// </summary>
        public string? TypeNameKey { get; set; }

        /// <summary>
        /// The type's color as a hex string (enriched): what the card shows when it has no Color
        /// of its own. The one source of a type's color; clients keep no palette of their own.
        /// </summary>
        public string TypeColor { get; set; } = string.Empty;

        // ---- type capabilities (enriched from the card-type catalog) ----
        // Gate behavior on these, not on the numeric Type - so custom types behave right.

        /// <summary>
        /// Eligible for the backlog / sprints / board (a real work item).
        /// </summary>
        public bool Schedulable { get; set; }

        /// <summary>
        /// Single-date timeline marker (Milestone); never on backlog/board.
        /// </summary>
        public bool TimelineMarker { get; set; }

        /// <summary>
        /// May hold child cards: a container.
        /// </summary>
        public bool CanContainChildren { get; set; }

        /// <summary>
        /// The rank of the level the card's type sits on (enriched): 0 for work, higher for a
        /// container. Null for a marker.
        /// </summary>
        public int? LevelRank { get; set; }
        public string? LevelName { get; set; }

        /// <summary>
        /// A container that can be planned into a sprint (enriched).
        /// </summary>
        public bool Plannable { get; set; }

        /// <summary>
        /// Workflow state name. Cards start in "New"; "Closed" means complete.
        /// </summary>
        public string State { get; set; } = "New";

        public long? Priority { get; set; }
        public long? SortOrder { get; set; }
        public int? StoryPoints { get; set; }

        /// <summary>
        /// A number that is different after every write to the card. An editor sends back the
        /// one it loaded (<see cref="UpdateCardDto.Version"/>), so that its save is refused
        /// when the card has changed since. It says only that the card changed: it does not
        /// count, and is not in any order.
        /// </summary>
        public uint Version { get; set; }

        /// <summary>
        /// Optional time tracking, in minutes.
        /// </summary>
        public int? AllocatedMinutes { get; set; }
        public int? SpentMinutes { get; set; }

        public DateTime? CompletedAt { get; set; }

        /// <summary>
        /// Optional planned start/due dates (timeline planning).
        /// </summary>
        public DateTime? StartDate { get; set; }
        public DateTime? DueDate { get; set; }

        /// <summary>
        /// Attention flag and blocked status (set via the board's context menu).
        /// </summary>
        public bool IsFlagged { get; set; }
        public bool IsBlocked { get; set; }
        public string? BlockedReason { get; set; }

        public Guid? AssignedUserId { get; set; }
        public string? AssignedUserName { get; set; }
        public string? AssignedUserImageUrl { get; set; }

        public int CommentCount { get; set; }

        /// <summary>
        /// How much of the card's checklist is done, out of how many items (enriched). Both 0
        /// when the card has no checklist.
        /// </summary>
        public int ChecklistDone { get; set; }
        public int ChecklistTotal { get; set; }

        /// <summary>
        /// For a CONTAINER card (an epic or custom container): how much work sits inside it.
        /// Enriched by the epics endpoint only - every other response leaves these at 0, because most
        /// cards are not containers and would carry three dead fields.
        /// </summary>
        /// <remarks>
        /// Direct members only: a subtask belongs to its parent, not to the parent's epic.
        /// </remarks>
        public int ItemCount { get; set; }
        public int DoneItemCount { get; set; }
        public int TotalPoints { get; set; }
        public int DonePoints { get; set; }

        /// <summary>
        /// Who deleted this card and when, read from the audit trail. Enriched by the
        /// archive endpoint only.
        /// </summary>
        /// <remarks>
        /// Null for rows deleted before the trail existed - the UI must say "deleted"
        /// without a name rather than inventing an actor.
        /// </remarks>
        public string? DeletedByName { get; set; }
        public DateTime? DeletedAt { get; set; }

        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public string CreatedByName { get; set; } = string.Empty;

        /// <summary>
        /// The card's plugin state as raw JSON, keyed at the top level by plugin key
        /// (plugin-contributed field values and lifecycle-hook data). Null when empty.
        /// </summary>
        public string? PluginState { get; set; }
    }
}
