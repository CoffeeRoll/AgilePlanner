namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// Payload for planning-board drag-and-drop: move a card between sprints/backlog without
    /// touching any other field (unlike the full-replace UpdateCardDto).
    /// </summary>
    public class AssignCardSprintDto
    {
        /// <summary>
        /// Target sprint; null moves the card to the backlog.
        /// </summary>
        public long? SprintId { get; set; }
    }
}
