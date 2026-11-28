using System;
using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// A saved arrangement of the planning page: a name and one to three columns
    /// (Specs/PlanningLayouts.md, "Layouts on the planning page").
    /// </summary>
    public class PlanningLayoutDto
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// The project it is shared with; null for a personal layout, which its owner sees in every
        /// project.
        /// </summary>
        public long? ProjectId { get; set; }

        /// <summary>
        /// The caller made it.
        /// </summary>
        public bool IsMine { get; set; }

        public int SortOrder { get; set; }
        public DateTime UpdatedAt { get; set; }

        /// <summary>
        /// Left to right.
        /// </summary>
        public List<PlanningLayoutColumnDto> Columns { get; set; } = new();
    }

    /// <summary>
    /// One column of a layout.
    /// </summary>
    public class PlanningLayoutColumnDto
    {
        /// <summary>
        /// "backlog", "sprints" or "level".
        /// </summary>
        public string Kind { get; set; } = string.Empty;

        /// <summary>
        /// The level a "level" column shows; null for the others.
        /// </summary>
        public long? LevelId { get; set; }
    }

    /// <summary>
    /// A new layout, or a change to one. On a change, a null member is left as it is.
    /// </summary>
    public class SavePlanningLayoutDto
    {
        public string? Name { get; set; }

        /// <summary>
        /// One to three, left to right, none repeated.
        /// </summary>
        public List<PlanningLayoutColumnDto>? Columns { get; set; }

        public int? SortOrder { get; set; }

        /// <summary>
        /// On create: share it with the project it is created in, which takes a project admin.
        /// Ignored on a change; sharing has its own call.
        /// </summary>
        public bool Shared { get; set; }
    }

    /// <summary>
    /// Shares a layout with a project, or (null) makes it personal again.
    /// </summary>
    public class SharePlanningLayoutDto
    {
        public long? ProjectId { get; set; }
    }
}
