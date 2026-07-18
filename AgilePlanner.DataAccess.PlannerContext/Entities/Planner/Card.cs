using System;
using System.Collections.Generic;
using System.Text.Json;
namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

public class Card : AuditableEntity
{
    public long ProjectId { get; set; }
    public long? BoardId { get; set; }
    public long? ColumnId { get; set; }
    public long? SwimlaneId { get; set; }

    /// <summary>The sprint this card is committed to. Null means it lives in the backlog.</summary>
    public long? SprintId { get; set; }

    /// <summary>Per-project sequence number, combined with the project key into refs like "AGP-42".</summary>
    public int Number { get; set; }

    /// <summary>Parent epic (a card of type Epic in the same project).</summary>
    public long? EpicId { get; set; }

    /// <summary>
    /// For Epic cards in a project under a Program (and ProgramEpic cards in a program under
    /// another Program): the parent ProgramEpic card, which lives in the PARENT program's
    /// project. Cross-project by design — validated up the program chain, never rendered by
    /// the same-project epic queries.
    /// </summary>
    public long? ProgramEpicId { get; set; }

    /// <summary>Display color (hex, e.g. "#7E57C2"). Used by Epic cards to tint their chip.</summary>
    public string? Color { get; set; }

    /// <summary>Free-form labels for filtering and search (a Postgres text[] column).
    /// Normalized on save: trimmed, deduped case-insensitively, capped.</summary>
    public List<string> Tags { get; set; } = new();


    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>Work item type (task, bug, story, etc.) so the product is not kanban-only.</summary>
    public CardType Type { get; set; } = CardType.Task;

    /// <summary>Workflow state name. Every card starts in "New" and is complete exactly when
    /// in "Closed" — independent of board structure, so editing columns can't corrupt
    /// completion. Board columns map to states (BoardColumn.MappedState); a card whose state
    /// no board column maps to is shown in the board's orphan list.</summary>
    public string State { get; set; } = WorkflowState.NewName;

    public long? Priority { get; set; }
    public long? SortOrder { get; set; }

    /// <summary>Estimation in story points.</summary>
    public int? StoryPoints { get; set; }

    /// <summary>Optional time tracking: minutes allocated to the item.</summary>
    public int? AllocatedMinutes { get; set; }

    /// <summary>Optional time tracking: minutes spent so far.</summary>
    public int? SpentMinutes { get; set; }

    /// <summary>Set when the card enters the "Closed" state; cleared when it leaves it.
    /// Drives sprint burndown/burnup reports.</summary>
    public DateTime? CompletedAt { get; set; }

    /// <summary>Attention marker (board right-click): highlights the card.</summary>
    public bool IsFlagged { get; set; }

    /// <summary>Blocked marker (board right-click): the card is waiting on something.</summary>
    public bool IsBlocked { get; set; }

    /// <summary>Optional note on what the card is blocked by; cleared when unblocked.</summary>
    public string? BlockedReason { get; set; }

    /// <summary>Optional planned start, for timeline (Gantt) planning.</summary>
    public DateTime? StartDate { get; set; }

    /// <summary>Optional due date, for timeline (Gantt) planning.</summary>
    public DateTime? DueDate { get; set; }

    /// <summary>The user this card is assigned to, if any.</summary>
    public Guid? AssignedUserId { get; set; }

    public JsonDocument? CustomFields { get; set; }
    public JsonDocument? PluginState { get; set; }
}

public enum CardType
{
    Task = 0,
    Bug = 1,
    Story = 2,
    Epic = 3,
    Feature = 4,

    /// <summary>Program-level epic; creatable only inside Program-type projects. Parents
    /// child-project Epics (and child-program ProgramEpics) via <see cref="Card.ProgramEpicId"/>.</summary>
    ProgramEpic = 5,

    /// <summary>A single-date marker on the program timeline (StartDate == DueDate).
    /// Creatable only inside Program-type projects.</summary>
    Milestone = 6,
}
