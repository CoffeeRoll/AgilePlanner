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

        /// <summary>0=Planned, 1=Active, 2=Completed.</summary>
        public int Status { get; set; }

        public int? CommittedPoints { get; set; }
        public DateTime? CompletedAt { get; set; }

        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }
}
