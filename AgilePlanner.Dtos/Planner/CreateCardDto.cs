using System;
using System.Collections.Generic;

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

        /// <summary>
        /// Parent card for a subtask (a Task in the same project); validated server-side.
        /// </summary>
        public long? ParentId { get; set; }

        /// <summary>
        /// Parent Program Epic (a ProgramEpic card in the project's parent program).
        /// </summary>
        public long? ProgramEpicId { get; set; }

        public string? Color { get; set; }

        /// <summary>
        /// Free-form labels (normalized server-side).
        /// </summary>
        public List<string>? Tags { get; set; }

        public required string Title { get; set; }

        public string? Description { get; set; }

        /// <summary>
        /// Work item type: 0=Task, 1=Bug, 2=Story, 3=Epic, 4=Feature.
        /// </summary>
        public int Type { get; set; }

        public long? Priority { get; set; }

        public int? StoryPoints { get; set; }

        /// <summary>
        /// Optional planned start/due dates (used by program items created on the timeline).
        /// </summary>
        public System.DateTime? StartDate { get; set; }
        public System.DateTime? DueDate { get; set; }

        public Guid? AssignedUserId { get; set; }
    }
}
