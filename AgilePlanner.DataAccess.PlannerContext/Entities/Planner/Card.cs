using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

public class Card : AuditableEntity, INumberedInProject
{
    public long ProjectId { get; set; }
    public long? BoardId { get; set; }
    public long? ColumnId { get; set; }
    public long? SwimlaneId { get; set; }

    /// <summary>
    /// The sprint this card is committed to. Null means it lives in the backlog.
    /// </summary>
    public long? SprintId { get; set; }

    /// <summary>
    /// Per-project sequence number, combined with the project key into refs like "AGP-42".
    /// </summary>
    public int Number { get; set; }

    /// <summary>
    /// Parent epic (a card of type Epic in the same project).
    /// </summary>
    public long? EpicId { get; set; }

    /// <summary>
    /// Parent card for a subtask - a same-project schedulable container (a Task). Distinct from
    /// <see cref="EpicId"/> (epic membership) and <see cref="ProgramEpicId"/> (cross-project
    /// program planning); this is the work-item decomposition hierarchy. See Specs/CardTypes.md.
    /// </summary>
    public long? ParentId { get; set; }

    /// <summary>
    /// For Epic cards in a project under a Program (and ProgramEpic cards in a program under
    /// another Program): the parent ProgramEpic card, which lives in the PARENT program's
    /// project. Cross-project by design - validated up the program chain, never rendered by
    /// the same-project epic queries.
    /// </summary>
    public long? ProgramEpicId { get; set; }

    /// <summary>
    /// Display color (hex, e.g. "#7E57C2"). Used by Epic cards to tint their chip.
    /// </summary>
    public string? Color { get; set; }

    /// <summary>
    /// Free-form labels for filtering and search (a Postgres text[] column).
    /// Normalized on save: trimmed, deduped case-insensitively, capped.
    /// </summary>
    public List<string> Tags { get; set; } = new();


    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>
    /// The card's type, as a FK to <see cref="CardTypeDefinition"/>. Built-in types keep
    /// their <see cref="CardType"/> enum value as the id (0..7); custom types use their row id.
    /// Behavior is resolved through <c>ICardTypeCatalog</c> / <see cref="BuiltInType"/>, never by
    /// casting this back to the enum.
    /// </summary>
    public long CardTypeId { get; set; } = (long)CardType.Task;

    /// <summary>
    /// The built-in enum this card is, or null when it is a custom type. Not mapped -
    /// a convenience for the epic/program/milestone logic that is specific to a particular
    /// built-in. A custom-typed card returns null, so it correctly fails every "is this a
    /// Milestone/Epic/ProgramEpic" check.
    /// </summary>
    [NotMapped]
    public CardType? BuiltInType =>
        BuiltInCardTypes.IsBuiltInId(CardTypeId) ? (CardType)CardTypeId : null;

    /// <summary>
    /// Workflow state name. Every card starts in "New" and is complete exactly when
    /// in "Closed" - independent of board structure, so editing columns can't corrupt
    /// completion. Board columns map to states (BoardColumn.MappedState); a card whose state
    /// no board column maps to is shown in the board's orphan list.
    /// </summary>
    public string State { get; set; } = WorkflowState.NewName;

    public long? Priority { get; set; }
    public long? SortOrder { get; set; }

    /// <summary>
    /// Estimation in story points.
    /// </summary>
    public int? StoryPoints { get; set; }

    /// <summary>
    /// Optional time tracking: minutes allocated to the item.
    /// </summary>
    public int? AllocatedMinutes { get; set; }

    /// <summary>
    /// Optional time tracking: minutes spent so far.
    /// </summary>
    public int? SpentMinutes { get; set; }

    /// <summary>
    /// Set when the card enters the "Closed" state; cleared when it leaves it.
    /// Drives sprint burndown/burnup reports.
    /// </summary>
    public DateTime? CompletedAt { get; set; }

    /// <summary>
    /// Attention marker (board right-click): highlights the card.
    /// </summary>
    public bool IsFlagged { get; set; }

    /// <summary>
    /// Blocked marker (board right-click): the card is waiting on something.
    /// </summary>
    public bool IsBlocked { get; set; }

    /// <summary>
    /// Optional note on what the card is blocked by; cleared when unblocked.
    /// </summary>
    public string? BlockedReason { get; set; }

    /// <summary>
    /// Optional planned start, for timeline (Gantt) planning.
    /// </summary>
    public DateTime? StartDate { get; set; }

    /// <summary>
    /// Optional due date, for timeline (Gantt) planning.
    /// </summary>
    public DateTime? DueDate { get; set; }

    /// <summary>
    /// The user this card is assigned to, if any.
    /// </summary>
    public Guid? AssignedUserId { get; set; }

    /// <summary>
    /// Arbitrary per-card data owned by plugins, namespaced by contributor key:
    /// <c>{ "triage": { "severity": "High" }, "otherplugin": { } }</c>.
    /// </summary>
    /// <remarks>
    /// This is the reason a plugin can add fields to a work item without a migration, and the
    /// reason core never interprets what is in here. Two writers, both in CardService and both
    /// merging rather than replacing, so one plugin's section can never clobber another's:
    /// values a user typed into contributed fields (ICardFieldContributor), and values returned
    /// by a lifecycle hook (ICardLifecycleHook).
    ///
    /// Keys are filtered against what the contributor declared before anything is written, so a
    /// crafted request cannot store arbitrary JSON here.
    /// </remarks>
    public JsonDocument? PluginState { get; set; }

    /// <summary>
    /// A number that is different after every write to this card, so that something holding an
    /// older copy can tell that it is older.
    /// </summary>
    /// <remarks>
    /// The database supplies it and the application never sets it: it is PostgreSQL's own
    /// record of which transaction last wrote the row. It says only that the card changed, not
    /// what changed or how many times, and it is not kept in step by anything, so it cannot
    /// be forgotten on a new write path.
    /// </remarks>
    public uint Version { get; set; }
}

public enum CardType
{
    Task = 0,
    Bug = 1,
    Story = 2,
    Epic = 3,
    Feature = 4,

    /// <summary>
    /// Program-level epic; creatable only inside Program-type projects. Parents
    /// child-project Epics (and child-program ProgramEpics) via <see cref="Card.ProgramEpicId"/>.
    /// </summary>
    ProgramEpic = 5,

    /// <summary>
    /// A single-date marker on the program timeline (StartDate == DueDate).
    Milestone = 6,

    /// <summary>
    /// A child item decomposing a Task (via <see cref="Card.ParentId"/>). Not
    /// schedulable on its own - managed under its parent, not on the backlog/board.
    /// </summary>
    Subtask = 7,
}
