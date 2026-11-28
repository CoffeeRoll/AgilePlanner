using System;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// One line of a card's checklist.
    /// </summary>
    public class ChecklistItemDto
    {
        public long Id { get; set; }
        public long CardId { get; set; }
        public string Title { get; set; } = string.Empty;
        public bool IsDone { get; set; }

        /// <summary>
        /// Order within the checklist, 0-based.
        /// </summary>
        public int Position { get; set; }

        /// <summary>
        /// When the item was ticked off, or null while it is open.
        /// </summary>
        public DateTime? CompletedAt { get; set; }
    }
}
