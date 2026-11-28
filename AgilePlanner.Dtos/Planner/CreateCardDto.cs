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

        /// <summary>
        /// The older name for <see cref="ParentId"/>, from when only an epic could be a parent.
        /// </summary>
        public long? EpicId { get; set; }

        /// <summary>
        /// The card's parent: the container it sits in, in this project or the program it sits
        /// under; validated server-side. Null for none, in which case <see cref="EpicId"/> and then
        /// <see cref="ProgramEpicId"/> are read instead.
        /// </summary>
        public long? ParentId { get; set; }

        /// <summary>
        /// The older name for <see cref="ParentId"/> when the parent was a Program Epic in the
        /// parent program.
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
