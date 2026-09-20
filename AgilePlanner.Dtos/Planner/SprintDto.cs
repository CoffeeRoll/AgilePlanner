using System;

namespace AgilePlanner.Dtos.Planner
{
    public class SprintDto
    {
        public long Id { get; set; }
        public long ProjectId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Goal { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public bool IsActive { get; set; }

        /// <summary>
        /// 0=Planned, 1=Active, 2=Completed.
        /// </summary>
        public int Status { get; set; }

        public int? CommittedPoints { get; set; }

        /// <summary>
        /// How many work items are in the sprint. Enriched on LIST responses only, so the
        /// browse list never fetches a sprint's cards just to draw a progress bar.
        /// </summary>
        public int ItemCount { get; set; }

        /// <summary>
        /// How many of those items are complete - the "tasks" measure's numerator.
        /// </summary>
        public int DoneItemCount { get; set; }

        /// <summary>
        /// Live story-point sum, and how much of it is complete. Raw numbers on purpose:
        /// the "use CommittedPoints when a completed sprint captured a scope" rule is presentation
        /// and lives in one place on the client (reports.ts), not in two.
        /// </summary>
        public int TotalPoints { get; set; }
        public int DonePoints { get; set; }
        public DateTime? CompletedAt { get; set; }

        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }
}
