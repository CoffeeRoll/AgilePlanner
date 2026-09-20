using System;

namespace AgilePlanner.Dtos.Planner
{
    public class RequirementDto
    {
        public long Id { get; set; }
        public long ProjectId { get; set; }
        public int Number { get; set; }

        /// <summary>
        /// Display ref, e.g. "REQ-7".
        /// </summary>
        public string RefCode { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;
        public string Body { get; set; } = string.Empty;
        public string Status { get; set; } = "draft";
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public string CreatedByName { get; set; } = string.Empty;

        /// <summary>
        /// How many resources this requirement links to (both edge directions) - the
        /// "is anything implementing or documenting this?" signal the browse list filters on.
        /// 0 means the requirement has never referenced anything. Enriched on LIST responses only;
        /// the editor renders the real references panel instead.
        /// </summary>
        public int LinkCount { get; set; }
    }

    public class CreateRequirementDto
    {
        public long ProjectId { get; set; }
        public required string Title { get; set; }
        public string? Body { get; set; }
        public string? Status { get; set; }
    }

    public class UpdateRequirementDto
    {
        public required string Title { get; set; }
        public string Body { get; set; } = string.Empty;
        public string Status { get; set; } = "draft";
    }
}
