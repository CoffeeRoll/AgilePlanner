using System;
using System.Collections.Generic;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>
    /// Request body for attaching a child project/program to a program.
    /// </summary>
    public class AttachProgramChildDto
    {
        public long ChildProjectId { get; set; }
    }

    /// <summary>
    /// The program's master timeline: its own Program Epics and Milestones plus every
    /// descendant epic, with task-based progress rollups (story points are deliberately
    /// not considered at the program level).
    /// </summary>
    public class ProgramTimelineDto
    {
        public long ProgramId { get; set; }
        public string ProgramName { get; set; } = string.Empty;
        public string ProgramKey { get; set; } = string.Empty;

        /// <summary>
        /// Direct children of this program (projects and programs).
        /// </summary>
        public List<ProgramChildDto> Children { get; set; } = new();

        /// <summary>
        /// Every plannable item: this program's ProgramEpics/Milestones and the
        /// direct children's epics (child-project Epics, child-program ProgramEpics).
        /// </summary>
        public List<ProgramTimelineItemDto> Items { get; set; } = new();
    }

    public class ProgramChildDto
    {
        public long ProjectId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Key { get; set; } = string.Empty;
        public bool IsProgram { get; set; }
    }

    public class ProgramTimelineItemDto
    {
        public long CardId { get; set; }
        public long ProjectId { get; set; }
        public string ProjectKey { get; set; } = string.Empty;
        public int Number { get; set; }
        public string Title { get; set; } = string.Empty;

        /// <summary>
        /// Card type: 3=Epic (child project), 5=ProgramEpic, 6=Milestone.
        /// </summary>
        public int Type { get; set; }

        /// <summary>
        /// The card's own color (hex). Null means the type's color, TypeColor.
        /// </summary>
        public string? Color { get; set; }

        /// <summary>
        /// The type's color as a hex string: what the item shows when it has no Color of its own.
        /// </summary>
        public string TypeColor { get; set; } = string.Empty;
        public DateTime? StartDate { get; set; }
        public DateTime? DueDate { get; set; }

        /// <summary>
        /// The card's parent, wherever it is.
        /// </summary>
        public long? ParentId { get; set; }

        /// <summary>
        /// The parent when it is in another project (the program above), for grouping a child
        /// project's container under this program's: an older name for <see cref="ParentId"/>.
        /// </summary>
        public long? ProgramEpicId { get; set; }

        /// <summary>
        /// A single-date marker rather than a bar.
        /// </summary>
        public bool TimelineMarker { get; set; }

        /// <summary>
        /// The rank of the level the card's type sits on; null for a marker.
        /// </summary>
        public int? LevelRank { get; set; }

        /// <summary>
        /// Task-based progress: completed/total tasks under this epic (rolled up
        /// recursively for ProgramEpics). Zero/zero for Milestones.
        /// </summary>
        public int DoneTasks { get; set; }
        public int TotalTasks { get; set; }

        /// <summary>
        /// The first day the open cards under this one fall on, at any depth and in any project of
        /// the program; null when none is dated. With <see cref="RollUpDueDate"/>, where its work is
        /// actually scheduled, whatever its own dates say.
        /// </summary>
        public DateTime? RollUpStartDate { get; set; }

        /// <summary>
        /// The last day the open cards under this one fall on; null when none is dated.
        /// </summary>
        public DateTime? RollUpDueDate { get; set; }

        /// <summary>
        /// The card itself is completed (its workflow state is Closed) - drives
        /// milestone check-off and overdue detection on the timeline.
        /// </summary>
        public bool Completed { get; set; }
    }

    /// <summary>
    /// Per-child-project health rollup (GET programs/{id}/report).
    /// </summary>
    public class ProgramReportDto
    {
        public long ProgramId { get; set; }
        public string ProgramName { get; set; } = string.Empty;
        public string ProgramKey { get; set; } = string.Empty;

        /// <summary>
        /// The program's own items (Program Epics count as the epics).
        /// </summary>
        public ProgramReportRowDto Own { get; set; } = new();

        /// <summary>
        /// One row per DIRECT child, each aggregated over that child's whole subtree.
        /// </summary>
        public List<ProgramReportRowDto> Rows { get; set; } = new();
    }

    public class ProgramReportRowDto
    {
        public long ProjectId { get; set; }
        public string Key { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public bool IsProgram { get; set; }

        public int DoneTasks { get; set; }
        public int TotalTasks { get; set; }

        /// <summary>
        /// Epic-level items (Epics; ProgramEpics for program rows). Overdue = past
        /// due and not completed.
        /// </summary>
        public int CompletedEpics { get; set; }
        public int TotalEpics { get; set; }
        public int OverdueEpics { get; set; }

        public int CompletedMilestones { get; set; }
        public int TotalMilestones { get; set; }
        public int OverdueMilestones { get; set; }

        /// <summary>
        /// The earliest incomplete dated milestone, if any.
        /// </summary>
        public string? NextMilestoneTitle { get; set; }
        public DateTime? NextMilestoneDate { get; set; }
        public bool NextMilestoneOverdue { get; set; }
    }
}
