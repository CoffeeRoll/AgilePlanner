using System;

namespace AgilePlanner.Dtos.Planner
{
    public class BoardDto
    {
        public long Id { get; set; }
        public long ProjectId { get; set; }
        public string Name { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public string CreatedByName { get; set; } = string.Empty;
    }
}
