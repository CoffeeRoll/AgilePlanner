namespace AgilePlanner.Dtos.Planner
{
    public class UpdateProjectDto
    {
        public required string Name { get; set; }

        public string? Description { get; set; }

        /// <summary>Workflow style: 0=Kanban, 1=Scrum, 2=Waterfall, 3=IssueTracker, 4=Generic.</summary>
        public int Type { get; set; }

        public long? ParentProjectId { get; set; }

        /// <summary>true=archive deleted cards, false=delete permanently, null=inherit from parent.</summary>
        public bool? ArchiveDeletedCards { get; set; }
    }
}
