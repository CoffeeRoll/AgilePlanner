using System;

namespace AgilePlanner.Dtos.Planner
{
    public class CreateSprintDto
    {
        public long ProjectId { get; set; }
        public required string Name { get; set; }
        public string? Goal { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
    }
}
