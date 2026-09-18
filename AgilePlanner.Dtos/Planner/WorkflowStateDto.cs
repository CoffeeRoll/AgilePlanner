namespace AgilePlanner.Dtos.Planner
{
    public class WorkflowStateDto
    {
        public long Id { get; set; }
        public long ProjectId { get; set; }

        /// <summary>
        /// Card type this workflow applies to: 0=Task, 1=Bug, 2=Story, 3=Epic, 4=Feature.
        /// </summary>
        public int CardType { get; set; }

        public string Name { get; set; } = string.Empty;
        public int Position { get; set; }

        /// <summary>
        /// True for the built-in "New"/"Closed" states - cannot be edited or deleted.
        /// </summary>
        public bool IsFixed { get; set; }
    }
}
