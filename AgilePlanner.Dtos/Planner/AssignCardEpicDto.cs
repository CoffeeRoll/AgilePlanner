namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// Epic-board drag-and-drop: move a card between epics without touching any other field.
    /// </summary>
    public class AssignCardEpicDto
    {
        /// <summary>
        /// Target epic card id; null removes the card from its epic.
        /// </summary>
        public long? EpicId { get; set; }
    }
}
