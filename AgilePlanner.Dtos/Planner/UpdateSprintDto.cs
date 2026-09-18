using System;

namespace AgilePlanner.Dtos.Planner
{
    public class UpdateSprintDto
    {
        public required string Name { get; set; }
        public string? Goal { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }

        /// <summary>
        /// 0=Planned, 1=Active, 2=Completed.
        /// </summary>
        public int Status { get; set; }
    }
}
