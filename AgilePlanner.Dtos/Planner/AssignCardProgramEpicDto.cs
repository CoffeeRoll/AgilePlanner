namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// Program-timeline assignment: move an epic under a Program Epic of the parent
    /// program without touching any other field (drives the bulk-assign workflow).
    /// </summary>
    public class AssignCardProgramEpicDto
    {
        /// <summary>
        /// Target Program Epic card id; null detaches the epic from its Program Epic.
        /// </summary>
        public long? ProgramEpicId { get; set; }
    }
}
