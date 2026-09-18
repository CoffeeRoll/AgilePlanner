namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// Adds an intermediate state to a project's workflow for one card type.
    /// </summary>
    public class CreateWorkflowStateDto
    {
        /// <summary>
        /// Card type this workflow applies to: 0=Task, 1=Bug, 2=Story, 3=Epic, 4=Feature.
        /// </summary>
        public int CardType { get; set; }

        public required string Name { get; set; }
    }
}
