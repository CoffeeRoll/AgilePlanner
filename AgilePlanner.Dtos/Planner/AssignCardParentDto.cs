namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// Sets (or clears, with null) a card's subtask parent - the narrow parent-only
    /// update, like AssignCardSprintDto / AssignCardEpicDto.
    /// </summary>
    public class AssignCardParentDto
    {
        public long? ParentId { get; set; }
    }
}
