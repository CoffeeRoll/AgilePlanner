using System;

namespace AgilePlanner.Dtos.Planner
{
    /// <summary>A CI/CD pipeline definition (Jenkinsfile), linked via the reference graph to
    /// the Jenkins job that runs it and the repo/work it builds.</summary>
    public class PipelineDto
    {
        public long Id { get; set; }
        public long ProjectId { get; set; }
        public int Number { get; set; }

        /// <summary>Display ref, e.g. "PL-3".</summary>
        public string RefCode { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;
        public string Definition { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public string CreatedByName { get; set; } = string.Empty;
    }

    public class CreatePipelineDto
    {
        public long ProjectId { get; set; }
        public required string Name { get; set; }
        public string? Definition { get; set; }
    }

    public class UpdatePipelineDto
    {
        public required string Name { get; set; }
        public string Definition { get; set; } = string.Empty;
    }
}
