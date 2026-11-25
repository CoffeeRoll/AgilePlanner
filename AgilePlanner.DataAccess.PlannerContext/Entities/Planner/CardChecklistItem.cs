using System;

namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// One line of a card's checklist: something to tick off on the way to finishing the card.
/// </summary>
/// <remarks>
/// <para>
/// A checklist item is not a card. It has no ref, no workflow, no sprint and no board place, so
/// nothing that counts work has to exclude it. It belongs to its card and goes when the card is
/// removed outright (an archived card keeps its checklist, so restoring it brings the list back).
/// </para>
/// <para>
/// Not an <c>AuditableEntity</c>: there is no soft delete for an item, and the audit trail records
/// every write to it anyway, including who ticked it off. See Specs/CardHierarchy.md, "Checklists".
/// </para>
/// </remarks>
public class CardChecklistItem
{
    /// <summary>
    /// The longest title an item may have. A checklist line is a short instruction, not a
    /// description; the card has one of those.
    /// </summary>
    public const int TitleMaxLength = 500;

    public long Id { get; set; }

    public long CardId { get; set; }

    public string Title { get; set; } = string.Empty;

    public bool IsDone { get; set; }

    /// <summary>
    /// Order within the card's checklist, 0-based.
    /// </summary>
    public int Position { get; set; }

    /// <summary>
    /// When the item was ticked off; cleared when it is unticked.
    /// </summary>
    public DateTime? CompletedAt { get; set; }
}
