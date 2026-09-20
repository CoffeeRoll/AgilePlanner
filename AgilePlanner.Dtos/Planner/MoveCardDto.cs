namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// Payload for drag-and-drop: move a card to a column + swimlane cell at a given position.
    /// </summary>
    public class MoveCardDto
    {
        public long? ColumnId { get; set; }

        public long? SwimlaneId { get; set; }

        /// <summary>
        /// Zero-based index within the target column+swimlane cell. Null keeps the
        /// card's current sort order - used for cross-lane/cross-column drops, where only
        /// same-cell drags may reposition.
        /// </summary>
        public int? TargetIndex { get; set; }
    }
}
