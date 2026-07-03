using System;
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

    /// <summary>Display color (hex, e.g. "#7E57C2"). Used by Epic cards to tint their chip.</summary>
    public string? Color { get; set; }

    /// <summary>Whether the card's planning-poker votes are revealed to everyone.</summary>
    public bool PokerRevealed { get; set; }

    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>Work item type (task, bug, story, etc.) so the product is not kanban-only.</summary>
    public CardType Type { get; set; } = CardType.Task;

    public long? Priority { get; set; }
    public long? SortOrder { get; set; }

    /// <summary>Estimation in story points.</summary>
    public int? StoryPoints { get; set; }

    /// <summary>Set when the card reaches the board's last ("done") column; cleared if moved back.
    /// Drives sprint burndown/burnup reports.</summary>
    public DateTime? CompletedAt { get; set; }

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
}
