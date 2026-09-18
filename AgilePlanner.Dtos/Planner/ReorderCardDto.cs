namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// List drag: places a card relative to a neighbor in its project's ordering
    /// (backlog and epic lists render that ordering). Set exactly one of the two;
    /// BeforeCardId wins when both are set. Both null moves the card to the end.
    /// </summary>
    public class ReorderCardDto
    {
        /// <summary>
        /// Place the card immediately before this card.
        /// </summary>
        public long? BeforeCardId { get; set; }

        /// <summary>
        /// Place the card immediately after this card.
        /// </summary>
        public long? AfterCardId { get; set; }
    }
}
