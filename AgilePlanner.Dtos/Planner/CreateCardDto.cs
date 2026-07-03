using System;

namespace AgilePlanner.Dtos.Planner
{
    public class CreateCardDto
    {
        public long ProjectId { get; set; }

        public long? BoardId { get; set; }

        public long? ColumnId { get; set; }

        public long? SwimlaneId { get; set; }

        public long? SprintId { get; set; }

        public long? EpicId { get; set; }

        public string? Color { get; set; }

        public required string Title { get; set; }

        public string? Description { get; set; }

        /// <summary>Work item type: 0=Task, 1=Bug, 2=Story, 3=Epic, 4=Feature.</summary>
        public int Type { get; set; }

        public long? Priority { get; set; }

        public int? StoryPoints { get; set; }

        public Guid? AssignedUserId { get; set; }
    }
}
