namespace AgilePlanner.Dtos.Planner
{
    public class CreateProjectDto
    {
        public required string Name { get; set; }

        public string? Description { get; set; }

        /// <summary>
        /// Optional short project key ("AGP"); generated from the name when omitted.
        /// </summary>
        public string? Key { get; set; }

        /// <summary>
        /// Workflow style: 0=Kanban, 1=Scrum, 2=Waterfall, 3=IssueTracker, 4=Generic.
        /// </summary>
        public int Type { get; set; }

        public long? ParentProjectId { get; set; }
    }
}
